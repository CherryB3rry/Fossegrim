using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Fossegrim.Contracts;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Media;
using Fossegrim.Server.Events;
using Fossegrim.Server.Installation;
using Fossegrim.Server.Logging;
using Fossegrim.Server.Networking;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using TSLib.Testing;

namespace Fossegrim.Server.Tests;

/// <summary>
/// The main test seam: the real server in memory, with fakes for everything outside and a fake clock.
/// Storage is real SQLite. Several servers can run on the same data directory one after the other.
/// </summary>
internal sealed partial class InMemoryServer(string dataDirectory, FakeTimeProvider clock) : WebApplicationFactory<Program>
{
	private readonly StringWriter output = new();

	/// <summary>The voice servers the bots connect to.</summary>
	public FakeVoice Voice { get; } = new();

	/// <summary>Where the bots find their tracks and audio.</summary>
	public FakeMedia Media { get; } = new();

	/// <summary>The programs of the machine and GitHub.</summary>
	public FakeTools Tools { get; } = new();

	/// <summary>Whether links are resolved by the real YouTube source, with yt-dlp from <see cref="Tools"/>.</summary>
	public bool RealMedia { get; init; }

	/// <summary>The events of the bots as the core publishes them.</summary>
	public ObservedBotEvents BotEvents { get; } = new();

	public string? Listen { get; init; }

	public string? PublicAddress { get; init; }

	/// <summary>Whether the server runs as the app starts it on the machine of its user.</summary>
	public bool Desktop { get; init; }

	/// <summary>Whether the bots connect through the real TeamSpeak adapter instead of <see cref="Voice"/>.</summary>
	public bool RealVoice { get; init; }

	/// <summary>Everything the server logged, with every value each entry carries.</summary>
	public RecordingLoggerProvider Logs { get; } = new();

	/// <summary>Everything the server printed to the console.</summary>
	public string Output => output.ToString();

	/// <summary>The code from the pairing link that the server printed on its start.</summary>
	public string PrintedCode()
	{
		StartServer();
		return CodeIn(Output);
	}

	public static string CodeIn(string text) => PairingLink().Match(text).Groups["code"].Value;

	public async Task<HttpResponseMessage> PostPairing(string? code, string? deviceName = "Test PC")
	{
		using var client = CreateClient();
		return await client.PostAsJsonAsync("/api/v1/pairing", new { code, deviceName }, TestContext.Current.CancellationToken);
	}

	public async Task FailPairing(int times)
	{
		for (var i = 0; i < times; i++)
		{
			using var response = await PostPairing("AAAA-AAAA");
			Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		}
	}

	public async Task<PairingResponse> Pair(string code, string deviceName = "Test PC")
	{
		using var response = await PostPairing(code, deviceName);
		response.EnsureSuccessStatusCode();
		var pairing = await response.Content.ReadFromJsonAsync<PairingResponse>(TestContext.Current.CancellationToken);
		return pairing!;
	}

	/// <summary>The status once the first check of the tools has ended.</summary>
	public Task<StatusResponse> CheckedStatus() => Eventually.Until(Status, status => status.Tools.YtDlp.State != ToolState.Checking);

	public async Task<StatusResponse> Status()
	{
		using var client = CreateClient();
		var status = await client.GetFromJsonAsync<StatusResponse>("/api/v1/status", TestContext.Current.CancellationToken);
		return status!;
	}

	public HttpClient CreateClientWithToken(string token)
	{
		var client = CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		return client;
	}

	/// <summary>
	/// Whether the token gets past authentication: a path that does not exist then answers 404 instead of 401.
	/// </summary>
	public async Task<bool> Accepts(string token)
	{
		using var client = CreateClientWithToken(token);
		using var response = await client.GetAsync("/api/v1/does-not-exist", TestContext.Current.CancellationToken);
		return response.StatusCode switch
		{
			HttpStatusCode.NotFound => true,
			HttpStatusCode.Unauthorized => false,
			var other => throw new InvalidOperationException($"Unexpected status {other}"),
		};
	}

	/// <summary>How long disposing waits for the server to close its log.</summary>
	private static readonly TimeSpan ClosePatience = TimeSpan.FromSeconds(10);

	/// <summary>The log of the started server.</summary>
	private LogFileProvider? log;

	protected override IHost CreateHost(IHostBuilder builder)
	{
		var host = base.CreateHost(builder);
		log = host.Services.GetRequiredService<LogFileProvider>();
		return host;
	}

	/// <summary>
	/// Returns once the server has closed its log, which it does as one of the last things. The entry point of the server
	/// runs as well and disposes the same host once it has stopped. When it gets there first, disposing the factory returns
	/// at once, while the server still closes its files on the thread of the entry point.
	/// </summary>
	public override async ValueTask DisposeAsync()
	{
		await base.DisposeAsync();
		if (log is not null)
			await log.Closed.WaitAsync(ClosePatience).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}

	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		builder.UseSetting("Fossegrim:DataDir", dataDirectory);
		builder.UseSetting("Fossegrim:Listen", Listen);
		builder.UseSetting("Fossegrim:PublicAddress", PublicAddress);
		if (Desktop)
			builder.UseSetting("Fossegrim:Desktop", "true");
		builder.ConfigureTestServices(services =>
		{
			services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
			if (!RealVoice)
				services.Replace(ServiceDescriptor.Singleton<IVoiceConnectionFactory>(Voice));
			Tools.ReplaceIn(services, dataDirectory);
			if (!RealMedia)
			{
				services.RemoveAll<IMediaSource>();
				services.AddSingleton<IMediaSource>(Media);
				services.RemoveAll<IAudioSourceFactory>();
				services.AddSingleton<IAudioSourceFactory>(Media);
			}
			services.Replace(ServiceDescriptor.Singleton<IBotEventSink>(provider =>
				BotEvents.Before(provider.GetRequiredService<EventConnections>())));
			services.AddSingleton<ILoggerProvider>(Logs);
			services.Replace(ServiceDescriptor.Singleton(new ConsoleOutput(output)));
			services.Replace(ServiceDescriptor.Singleton<IMachineAddress>(new FakeMachineAddress()));
			// The machine that runs the tests may have admin rights, as CI on Windows has; the server would refuse to run.
			services.Replace(ServiceDescriptor.Singleton<IOperatingSystem>(new FakeOperatingSystem()));
		});
	}

	private sealed class FakeMachineAddress : IMachineAddress
	{
		public string Find() => "192.0.2.7";
	}

	[GeneratedRegex(@"fossegrim://\S+/pair\?code=(?<code>[^\s&]+)")]
	private static partial Regex PairingLink();
}
