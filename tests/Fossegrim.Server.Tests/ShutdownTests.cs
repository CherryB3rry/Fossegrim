using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fossegrim.Server.Tests;

public sealed class ShutdownTests : ServerTest
{
	[Fact]
	public async Task OwnerStopsTheServer()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var stopping = Stopping(server);

		using var response = await owner.Post("/api/v1/server/shutdown");

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		await Stops(stopping);
		Assert.Contains(server.Logs.Entries, entry => entry.Level == LogLevel.Information
			&& entry.Message.Contains("Test PC", StringComparison.Ordinal)
			&& entry.Message.Contains("stopped the server", StringComparison.Ordinal));
	}

	[Fact]
	public async Task OperatorMayNotStopTheServer()
	{
		var server = StartServer();
		await server.Pair(server.PrintedCode());
		using var operatorDevice = await PairOperator(server);
		var stopping = Stopping(server);

		using var response = await operatorDevice.Post("/api/v1/server/shutdown");

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.False(stopping.IsCancellationRequested);
	}

	[Fact]
	public async Task StoppedServerEndsWithoutError()
	{
		var cancellation = TestContext.Current.CancellationToken;
		using var program = ProgramRun.Start(["--data-dir", DataDirectory, "--listen", "127.0.0.1:0"]);
		var link = await program.WaitFor(@"fossegrim://(?<host>[^/]+)/pair\?code=(?<code>[^\s&]+)", cancellation);
		using var client = new HttpClient { BaseAddress = new Uri($"http://{link.Groups["host"].Value}/") };
		using var paired = await client.Post("/api/v1/pairing", new { code = link.Groups["code"].Value, deviceName = "Test PC" });
		var token = (await paired.Read<Contracts.PairingResponse>()).Token;
		client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

		using var response = await client.Post("/api/v1/server/shutdown");

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal(0, await program.Exited(cancellation));
	}

	/// <summary>Completes once the server starts to stop; the hang guard is only there so that the test run does not hang.</summary>
	private static async Task Stops(CancellationToken stopping)
	{
		var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		using var registration = stopping.Register(stopped.SetResult);
		await stopped.Task.WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
	}

	/// <summary>Set when the server starts to stop. The host is gone right after.</summary>
	private static CancellationToken Stopping(InMemoryServer server) =>
		server.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
}
