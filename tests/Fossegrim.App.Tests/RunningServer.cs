using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Fossegrim.Contracts;
using BotSettings = Fossegrim.Contracts.BotSettings;
using BotState = Fossegrim.Contracts.BotState;
using ChatRoles = Fossegrim.Contracts.ChatRoles;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Media;
using Fossegrim.Media.Processes;
using Fossegrim.Media.Tools;
using Fossegrim.Server;
using Fossegrim.Server.Tests;
using System.Net.WebSockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Fossegrim.App.Tests;

/// <summary>
/// The real server on a loopback socket, as the app reaches it over the network: with network access it serves HTTPS
/// with its own certificate. Voice servers, programs and GitHub are fakes.
/// </summary>
internal sealed partial class RunningServer : IAsyncDisposable
{
	private readonly WebApplication app;
	private readonly StringWriter output;

	private RunningServer(WebApplication app, StringWriter output, FakeVoice voice, FakeMedia media, RequestLog requests,
		Programs programs, EventHangUp hangUp)
	{
		this.app = app;
		this.output = output;
		Voice = voice;
		Media = media;
		this.requests = requests;
		this.programs = programs;
		this.hangUp = hangUp;
	}

	private readonly EventHangUp hangUp;

	/// <summary>
	/// While set, the server takes the connection for events and closes it before the handshake of SignalR, as a server
	/// does that is just stopping.
	/// </summary>
	public bool HangsUpOnEvents
	{
		get => hangUp.On;
		set => hangUp.On = value;
	}

	/// <summary>How often the server hung up on a connection for events.</summary>
	public int EventHangUps => hangUp.Count;

	private readonly Programs programs;

	private readonly RequestLog requests;

	public FakeVoice Voice { get; }

	/// <summary>The tracks of YouTube, which knows only what the test adds.</summary>
	public FakeMedia Media { get; }

	/// <summary>
	/// The requests the server answered, as <c>GET /api/v1/bots by Test PC: 200</c>. Only while the server logs at Debug.
	/// </summary>
	public IReadOnlyList<string> Requests => requests.Entries;

	/// <summary>Where the server can be reached: <c>https://127.0.0.1:port/</c>, or <c>http://</c> without network access.</summary>
	public Uri Address => new(app.Urls.Single());

	/// <summary>The pairing link the server printed on its first start.</summary>
	public string PrintedLink => PairingLink().Match(output.ToString()).Value;

	/// <summary>The printed link, with the address where the server can really be reached.</summary>
	public string LinkTo(int port) => Regex.Replace(PrintedLink, "^fossegrim://[^/]+/", $"fossegrim://127.0.0.1:{port}/");

	/// <inheritdoc cref="LinkTo(int)"/>
	public string Link => LinkTo(Address.Port);

	/// <param name="networkAccess">Whether others can reach the server, which then serves HTTPS only.</param>
	/// <param name="desktop">
	/// Whether the server runs as the app starts it on this machine: on the given port, and it ends when it is stopped,
	/// as the program does.
	/// </param>
	public static async Task<RunningServer> Start(string dataDirectory, bool networkAccess = true, bool desktop = false,
		int port = 0)
	{
		var output = new StringWriter();
		var voice = new FakeVoice { ConnectsAtOnce = true };
		var media = new FakeMedia();
		var requests = new RequestLog();
		var programs = new Programs();
		var hangUp = new EventHangUp();
		var app = ServerProgram.CreateApp(
			[
				$"--Fossegrim:DataDir={dataDirectory}",
				$"--Fossegrim:Listen={(networkAccess ? "192.0.2.1:5443" : $"127.0.0.1:{port}")}",
				$"--Fossegrim:Desktop={desktop}",
			],
			output,
			services =>
			{
				services.Replace(ServiceDescriptor.Singleton<IVoiceConnectionFactory>(voice));
				services.RemoveAll<IMediaSource>();
				services.AddSingleton<IMediaSource>(media);
				services.RemoveAll<IAudioSourceFactory>();
				services.AddSingleton<IAudioSourceFactory>(media);
				services.Replace(ServiceDescriptor.Singleton<IProcessRunner>(programs));
				services.Replace(ServiceDescriptor.Singleton<ISearchPath>(programs));
				services.Replace(ServiceDescriptor.Singleton(provider =>
					new GitHubReleases(new Offline(), provider.GetRequiredService<TimeProvider>())));
				// Nothing on the console of the test run.
				services.RemoveAll<ILoggerProvider>();
				services.AddSingleton<ILoggerProvider>(requests);
				services.AddSingleton<IStartupFilter>(hangUp);
				if (networkAccess)
					services.Replace(ServiceDescriptor.Singleton<IConnectionListenerFactory>(new LoopbackTransport()));
			});
		ServerProgram.Prepare(app);
		await app.StartAsync(TestContext.Current.CancellationToken);
		var server = new RunningServer(app, output, voice, media, requests, programs, hangUp);
		if (desktop)
			app.Lifetime.ApplicationStopping.Register(() => _ = server.Stop());
		return server;
	}

	/// <summary>Whether the server was told to stop.</summary>
	public bool Stopping => app.Lifetime.ApplicationStopping.IsCancellationRequested;

	/// <summary>Completes once the server has stopped and no longer listens.</summary>
	public Task Stopped
	{
		get
		{
			var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			app.Lifetime.ApplicationStopped.Register(stopped.SetResult);
			return stopped.Task;
		}
	}

	/// <summary>A client of the API with the token of a device.</summary>
	public HttpClient ClientWith(string token)
	{
		var handler = new SocketsHttpHandler();
		// The test knows that it talks to its own server.
		handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
		var client = new HttpClient(handler) { BaseAddress = Address };
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		return client;
	}

	/// <summary>Creates a bot as the device of the token and connects it.</summary>
	public async Task<Guid> CreateConnectedBot(string token, string nickname = "Music")
	{
		using var client = ClientWith(token);
		using var created = await client.PostAsJsonAsync("/api/v1/bots",
			new BotSettingsRequest("ts.example.net", nickname, null, null, null), TestContext.Current.CancellationToken);
		created.EnsureSuccessStatusCode();
		var bot = (await created.Content.ReadFromJsonAsync<BotState>(TestContext.Current.CancellationToken))!;
		await Connect(token, bot.Id);
		return bot.Id;
	}

	public async Task Connect(string token, Guid bot)
	{
		using var client = ClientWith(token);
		using var response = await client.PostAsync($"/api/v1/bots/{bot}/connect", null, TestContext.Current.CancellationToken);
		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
	}

	public async Task Disconnect(string token, Guid bot)
	{
		using var client = ClientWith(token);
		using var response = await client.PostAsync($"/api/v1/bots/{bot}/disconnect", null, TestContext.Current.CancellationToken);
		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
	}

	/// <summary>Who may control a bot in chat, as an Owner reads it.</summary>
	public async Task<ChatRoles> RolesOf(string ownerToken, Guid bot)
	{
		using var client = ClientWith(ownerToken);
		return (await client.GetFromJsonAsync<ChatRoles>($"/api/v1/bots/{bot}/roles", TestContext.Current.CancellationToken))!;
	}

	public async Task SetRoles(string ownerToken, Guid bot, ChatRoles roles)
	{
		using var client = ClientWith(ownerToken);
		using var response = await client.PutAsJsonAsync($"/api/v1/bots/{bot}/roles", roles, TestContext.Current.CancellationToken);
		response.EnsureSuccessStatusCode();
	}

	public async Task<IReadOnlyList<PairedDevice>> Devices(string ownerToken)
	{
		using var client = ClientWith(ownerToken);
		return (await client.GetFromJsonAsync<DeviceList>("/api/v1/devices", TestContext.Current.CancellationToken))!.Devices;
	}

	/// <summary>Pairs another device with a code an Owner created, without the app.</summary>
	public async Task PairDevice(string ownerToken, DeviceRole role, string deviceName)
	{
		using var client = ClientWith(ownerToken);
		using var response = await client.PostAsJsonAsync("/api/v1/pairing-codes", new CreatePairingCodeRequest(role),
			TestContext.Current.CancellationToken);
		response.EnsureSuccessStatusCode();
		var code = (await response.Content.ReadFromJsonAsync<PairingCodeResponse>(TestContext.Current.CancellationToken))!.Code;
		await PairWithCode(code, deviceName);
	}

	/// <summary>Pairs another device with a code an Owner created, without the app.</summary>
	/// <returns>Its token.</returns>
	public async Task<string> NewDevice(string ownerToken, DeviceRole role, string deviceName)
	{
		using var client = ClientWith(ownerToken);
		using var created = await client.PostAsJsonAsync("/api/v1/pairing-codes", new CreatePairingCodeRequest(role),
			TestContext.Current.CancellationToken);
		created.EnsureSuccessStatusCode();
		var code = (await created.Content.ReadFromJsonAsync<PairingCodeResponse>(TestContext.Current.CancellationToken))!.Code;
		using var anyone = ClientWith("none");
		using var paired = await anyone.PostAsJsonAsync("/api/v1/pairing", new PairingRequest(code, deviceName),
			TestContext.Current.CancellationToken);
		paired.EnsureSuccessStatusCode();
		return (await paired.Content.ReadFromJsonAsync<PairingResponse>(TestContext.Current.CancellationToken))!.Token;
	}

	/// <summary>Revokes the device of that name.</summary>
	public async Task Revoke(string ownerToken, string deviceName)
	{
		var device = (await Devices(ownerToken)).Single(device => device.Name == deviceName);
		using var client = ClientWith(ownerToken);
		using var response = await client.DeleteAsync($"/api/v1/devices/{device.Id}", TestContext.Current.CancellationToken);
		response.EnsureSuccessStatusCode();
	}

	/// <summary>Pairs a device without the app.</summary>
	/// <returns>The role of the new device.</returns>
	public async Task<DeviceRole> PairWithCode(string code, string deviceName)
	{
		using var client = ClientWith("none");
		using var response = await client.PostAsJsonAsync("/api/v1/pairing", new PairingRequest(code, deviceName),
			TestContext.Current.CancellationToken);
		response.EnsureSuccessStatusCode();
		return (await response.Content.ReadFromJsonAsync<PairingResponse>(TestContext.Current.CancellationToken))!.Role;
	}

	/// <summary>Makes the device of that name an Owner.</summary>
	public async Task Promote(string ownerToken, string deviceName)
	{
		var device = (await Devices(ownerToken)).Single(device => device.Name == deviceName);
		using var client = ClientWith(ownerToken);
		using var response = await client.PatchAsJsonAsync($"/api/v1/devices/{device.Id}", new ChangeDeviceRequest(null, DeviceRole.Owner),
			TestContext.Current.CancellationToken);
		response.EnsureSuccessStatusCode();
	}

	/// <summary>From now on the server logs every request.</summary>
	public async Task LogRequests(string ownerToken)
	{
		using var client = ClientWith(ownerToken);
		using var response = await client.PutAsJsonAsync("/api/v1/server/settings",
			new { logging = new { level = "debug" } }, TestContext.Current.CancellationToken);
		response.EnsureSuccessStatusCode();
	}

	/// <summary>Has the bots write in chat in the language, as an Owner sets it.</summary>
	public async Task SetChatLanguage(string ownerToken, Language language)
	{
		using var client = ClientWith(ownerToken);
		using var response = await client.PutAsJsonAsync("/api/v1/server/settings",
			new ServerSettingsRequest(Language: new LanguageSettings(language)), TestContext.Current.CancellationToken);
		response.EnsureSuccessStatusCode();
	}

	/// <summary>Pairs a device without the app, with the code of the printed link.</summary>
	/// <returns>Its token.</returns>
	public async Task<string> PairWithoutApp(string deviceName = "Other PC")
	{
		using var client = ClientWith("none");
		var code = Regex.Match(PrintedLink, "code=([^&]+)").Groups[1].Value;
		using var response = await client.PostAsJsonAsync("/api/v1/pairing", new PairingRequest(Uri.UnescapeDataString(code), deviceName),
			TestContext.Current.CancellationToken);
		response.EnsureSuccessStatusCode();
		return (await response.Content.ReadFromJsonAsync<PairingResponse>(TestContext.Current.CancellationToken))!.Token;
	}

	/// <summary>A pairing link for an Operator, created by an Owner, with the address where the server can be reached.</summary>
	public async Task<string> OperatorLink(string ownerToken)
	{
		using var client = ClientWith(ownerToken);
		using var response = await client.PostAsJsonAsync("/api/v1/pairing-codes", new CreatePairingCodeRequest(DeviceRole.Operator),
			TestContext.Current.CancellationToken);
		response.EnsureSuccessStatusCode();
		var link = (await response.Content.ReadFromJsonAsync<PairingCodeResponse>(TestContext.Current.CancellationToken))!.Link;
		return Regex.Replace(link, "^fossegrim://[^/]+/", $"fossegrim://127.0.0.1:{Address.Port}/");
	}

	public async Task<IReadOnlyList<BotSummary>> Bots(string token)
	{
		using var client = ClientWith(token);
		return (await client.GetFromJsonAsync<IReadOnlyList<BotSummary>>("/api/v1/bots", TestContext.Current.CancellationToken))!;
	}

	/// <summary>The settings of a bot as an Owner reads them.</summary>
	public async Task<BotSettings> SettingsOf(string ownerToken, Guid bot)
	{
		using var client = ClientWith(ownerToken);
		return (await client.GetFromJsonAsync<BotSettings>($"/api/v1/bots/{bot}/settings", TestContext.Current.CancellationToken))!;
	}

	public async Task<SetupState?> Setup()
	{
		using var client = ClientWith("none");
		var status = await client.GetFromJsonAsync<StatusResponse>("/api/v1/status", TestContext.Current.CancellationToken);
		return status!.Setup;
	}

	private Task? stopped;

	private Task Stop()
	{
		lock (app)
			return stopped ??= app.StopAsync(CancellationToken.None);
	}

	public async ValueTask DisposeAsync()
	{
		await Stop();
		await app.DisposeAsync();
		output.Dispose();
	}

	[GeneratedRegex(@"fossegrim://\S+/pair\?\S+")]
	private static partial Regex PairingLink();

	/// <summary>Whatever the server listens on becomes a free loopback port, so that nothing is opened to the network.</summary>
	private sealed class LoopbackTransport : IConnectionListenerFactory
	{
		private readonly SocketTransportFactory sockets = new(
			Options.Create(new SocketTransportOptions()), NullLoggerFactory.Instance);

		public ValueTask<IConnectionListener> BindAsync(EndPoint endpoint, CancellationToken cancellationToken = default) =>
			sockets.BindAsync(new IPEndPoint(IPAddress.Loopback, 0), cancellationToken);
	}

	/// <summary>Comes before everything the server itself does with a request.</summary>
	private sealed class EventHangUp : IStartupFilter
	{
		private int count;

		public volatile bool On;

		public int Count => Volatile.Read(ref count);

		public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
		{
			app.UseWhen(context => On && context.Request.Path.StartsWithSegments("/hubs/events"), events =>
			{
				events.UseWebSockets();
				events.Run(async context =>
				{
					if (!context.WebSockets.IsWebSocketRequest)
					{
						context.Response.StatusCode = StatusCodes.Status400BadRequest;
						return;
					}
					using var socket = await context.WebSockets.AcceptWebSocketAsync();
					await socket.CloseAsync(WebSocketCloseStatus.EndpointUnavailable, "Stopping", CancellationToken.None);
					Interlocked.Increment(ref count);
				});
			});
			next(app);
		};
	}

	private sealed class RequestLog : ILoggerProvider
	{
		private readonly System.Collections.Concurrent.ConcurrentQueue<string> entries = new();

		public IReadOnlyList<string> Entries => [.. entries];

		public ILogger CreateLogger(string categoryName) =>
			categoryName == "Fossegrim.Server.Logging.RequestLogging" ? new Logger(entries) : NullLogger.Instance;

		public void Dispose() { }

		private sealed class Logger(System.Collections.Concurrent.ConcurrentQueue<string> entries) : ILogger
		{
			public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

			public bool IsEnabled(LogLevel logLevel) => true;

			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
				Func<TState, Exception?, string> formatter) => entries.Enqueue(formatter(state, exception));
		}
	}

	/// <summary>Puts a program on the search path of the server that prints <paramref name="output"/>.</summary>
	public void Install(string program, string output) => programs.Install(program, output);

	/// <summary>A machine without yt-dlp, ffmpeg and Deno, until the test installs one.</summary>
	private sealed class Programs : IProcessRunner, ISearchPath
	{
		private System.Collections.Immutable.ImmutableDictionary<string, string> installed =
			System.Collections.Immutable.ImmutableDictionary<string, string>.Empty;

		public void Install(string program, string output) =>
			System.Collections.Immutable.ImmutableInterlocked.Update(ref installed, all => all.SetItem(PathOf(program), output));

		public string? Find(string program) => installed.ContainsKey(PathOf(program)) ? PathOf(program) : null;

		public Task<ProcessResult> RunAsync(ProcessRequest request, ProcessLimits limits, CancellationToken cancellationToken) =>
			installed.TryGetValue(request.FileName, out var output)
				? Task.FromResult(new ProcessResult(0, output, ""))
				: Task.FromException<ProcessResult>(new Core.Media.MediaException(Core.Media.MediaProblem.ToolFailed, "not installed"));

		private static string PathOf(string program) => $"/usr/bin/{program}";

		public IRunningProcess Start(ProcessRequest request, int maxErrorBytes) =>
			throw new Core.Media.MediaException(Core.Media.MediaProblem.ToolFailed, "not installed");
	}

	private sealed class Offline : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
			throw new HttpRequestException("offline");
	}
}
