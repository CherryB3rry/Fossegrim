using System.Diagnostics;
using Fossegrim.App.Connection;
using Fossegrim.App.Desktop;
using Fossegrim.App.Pairing;
using Fossegrim.Contracts;
using Fossegrim.Server.Tests;

namespace Fossegrim.App.Tests;

/// <summary>The real server program, started by the app in a process of its own.</summary>
public sealed class ServerProgramTests : IDisposable
{
	/// <summary>The discard port of the machine itself, where nothing listens.</summary>
	private const string Unreachable = "http://127.0.0.1:9";

	/// <summary>Only so that a program that never ends does not hang the test run.</summary>
	private static readonly TimeSpan HangGuard = TimeSpan.FromMinutes(2);

	private readonly TemporaryDirectory directory = new();
	private readonly int port = FixedPorts.Next();

	[Fact]
	public async Task ServerRunsOnByItselfUntilAnOwnerStopsIt()
	{
		// The real program inherits the rights of the test run, and refuses to run with admin rights, as CI on Windows has.
		Assert.SkipWhen(Environment.IsPrivilegedProcess, "The server does not run with admin rights.");
		var cancellation = TestContext.Current.CancellationToken;
		var dataDirectory = directory.NewPath("data");
		var launcher = new Recording(new ServerProcessLauncher(ProgramFile, ["--listen", $"127.0.0.1:{port}"], Offline));
		// A real program, which takes as long as it takes to start and to end.
		var local = new LocalServer(new DesktopEnvironment(dataDirectory, port, launcher, new FakeAutostart()), TimeProvider.System);

		await local.EnsureRunning(cancellation);
		var link = Assert.IsType<PairingLink>(await local.TakeOwnerLink(wait: true, cancellation));
		var paired = await new Pairer("Test PC", TimeProvider.System).Pair(link.Server, link.Code, cancellation);
		var process = Assert.IsType<ServerProcessLauncher.StartedProcess>(launcher.Started).Process;
		try
		{
			Assert.Equal(DeviceRole.Owner, paired.Role);

			using var api = new ServerApi(paired.Server, new CertificatePin(null), paired.Token);
			await api.Shutdown(cancellation);

			using var hangGuard = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
			hangGuard.CancelAfter(HangGuard);
			await process.WaitForExitAsync(hangGuard.Token);
			Assert.Equal(0, process.ExitCode);
			Assert.False(await local.IsRunning(cancellation));
		}
		finally
		{
			if (!process.HasExited)
				process.Kill();
			process.Dispose();
		}
	}

	[Fact]
	public async Task OnLinuxTheServerLeavesTheSessionAndTheStreamsOfTheApp()
	{
		if (!OperatingSystem.IsLinux())
			Assert.Skip("The session and the streams of a process are read from /proc, which only Linux has.");
		var cancellation = TestContext.Current.CancellationToken;
		var launcher = new Recording(new ServerProcessLauncher(ProgramFile, ["--listen", $"127.0.0.1:{port}"], Offline));
		var local = new LocalServer(new DesktopEnvironment(directory.NewPath("data"), port, launcher, new FakeAutostart()),
			TimeProvider.System);

		await local.EnsureRunning(cancellation);
		var process = Assert.IsType<ServerProcessLauncher.StartedProcess>(launcher.Started).Process;
		try
		{
			// Ctrl+C in a terminal reaches its process group, and closing it the session: neither is the one of the app.
			Assert.Equal(process.Id, SessionOf(process.Id.ToString()));
			Assert.NotEqual(SessionOf("self"), SessionOf(process.Id.ToString()));
			Assert.Equal("/dev/null", new FileInfo($"/proc/{process.Id}/fd/0").LinkTarget);
		}
		finally
		{
			process.Kill();
			await process.WaitForExitAsync(cancellation);
			process.Dispose();
		}
	}

	/// <summary>The session of the process, from the fields of /proc after its name, which may hold anything.</summary>
	private static int SessionOf(string process)
	{
		var stat = File.ReadAllText($"/proc/{process}/stat");
		return int.Parse(stat[(stat.LastIndexOf(')') + 2)..].Split(' ')[3], System.Globalization.CultureInfo.InvariantCulture);
	}

	[Fact]
	public void TheServerIsFoundInTheFolderOfTheApp()
	{
		var app = directory.NewPath("app");
		Directory.CreateDirectory(Path.Combine(app, "server"));
		var program = Path.Combine(app, "server", OperatingSystem.IsWindows() ? "fossegrim-server.exe" : "fossegrim-server");

		Assert.Null(ServerProcessLauncher.BundledProgram(app));
		File.WriteAllText(program, "");
		Assert.Equal(program, ServerProcessLauncher.BundledProgram(app));
	}

	public void Dispose() => directory.Dispose();

	/// <summary>The program that the build put next to the tests.</summary>
	private static string ProgramFile =>
		Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "fossegrim-server.exe" : "fossegrim-server");

	/// <summary>The server asks GitHub for yt-dlp on its start. Through a proxy that cannot be reached, nothing leaves the machine.</summary>
	private static void Offline(ProcessStartInfo start)
	{
		foreach (var proxy in new[] { "HTTPS_PROXY", "HTTP_PROXY", "ALL_PROXY", "https_proxy", "http_proxy", "all_proxy" })
			start.Environment[proxy] = Unreachable;
		start.Environment.Remove("NO_PROXY");
		start.Environment.Remove("no_proxy");
	}

	private sealed class Recording(IServerLauncher launcher) : IServerLauncher
	{
		public IStartedServer? Started { get; private set; }

		public IStartedServer Start(string dataDirectory) => Started = launcher.Start(dataDirectory);
	}
}
