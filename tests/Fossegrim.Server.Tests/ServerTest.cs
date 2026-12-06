using System.Text;

namespace Fossegrim.Server.Tests;

/// <summary>Base of tests on the main seam. Starts servers that share one fresh data directory and clock.</summary>
public abstract class ServerTest : IDisposable
{
	private readonly TemporaryDirectory directory = new();
	private readonly List<InMemoryServer> servers = [];

	protected ServerTest() => DataDirectory = directory.NewPath("data");

	protected string DataDirectory { get; }

	private protected TestClock Clock { get; } = new(new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.Zero));

	/// <param name="prepare">Sets up the fakes of the server before it starts.</param>
	private protected InMemoryServer StartServer(string? listen = null, string? publicAddress = null, bool realVoice = false,
		Action<InMemoryServer>? prepare = null, bool realMedia = false, bool desktop = false)
	{
		var server = new InMemoryServer(DataDirectory, Clock)
		{
			Listen = listen, PublicAddress = publicAddress, RealVoice = realVoice, RealMedia = realMedia, Desktop = desktop,
		};
		servers.Add(server);
		prepare?.Invoke(server);
		server.StartServer();
		return server;
	}

	/// <summary>A client with the token of a newly paired device.</summary>
	private protected Task<HttpClient> PairOwner(InMemoryServer server) => Pair(server, "--owner");

	/// <summary>A client with the token of a newly paired device. The first device ever would be an Owner.</summary>
	private protected Task<HttpClient> PairOperator(InMemoryServer server) => Pair(server);

	/// <inheritdoc cref="PairOwner"/>
	private protected Task<(HttpClient Client, string Token)> PairOwnerWithToken(InMemoryServer server) =>
		PairWithToken(server, "--owner");

	/// <inheritdoc cref="PairOperator"/>
	private protected Task<(HttpClient Client, string Token)> PairOperatorWithToken(InMemoryServer server) =>
		PairWithToken(server);

	private async Task<HttpClient> Pair(InMemoryServer server, params string[] options) =>
		(await PairWithToken(server, options)).Client;

	private async Task<(HttpClient Client, string Token)> PairWithToken(InMemoryServer server, params string[] options)
	{
		var run = await CommandRun.Start(["pair", "--data-dir", DataDirectory, .. options], Clock);
		var pairing = await server.Pair(InMemoryServer.CodeIn(run.Output));
		return (server.CreateClientWithToken(pairing.Token), pairing.Token);
	}

	/// <summary>The code that <c>fossegrim-server pair</c> prints for this test's data directory.</summary>
	protected async Task<string> PairCommandCode(params string[] options)
	{
		var run = await CommandRun.Start(["pair", "--data-dir", DataDirectory, .. options], Clock);
		return InMemoryServer.CodeIn(run.Output);
	}

	/// <summary>
	/// A file of the data directory while the server may still write it. Windows refuses to open a file only for reading
	/// that another process has open for writing, as the server has its log.
	/// </summary>
	protected static async Task<string> ReadWhileTheServerRuns(string file, Encoding encoding)
	{
		await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		using var reader = new StreamReader(stream, encoding);
		return await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
	}

	public void Dispose()
	{
		servers.ForEach(server => server.Dispose());
		directory.Dispose();
		GC.SuppressFinalize(this);
	}
}
