namespace Fossegrim.Server.Tests;

public sealed class CommandLineTests : ServerTest
{
	[Theory]
	[InlineData("--data-dri", "/tmp/x")]
	[InlineData("pear")]
	[InlineData("--owner")]
	[InlineData("--data-dri=/tmp/x")]
	[InlineData("pair", "--owner=true")]
	[InlineData("pair", "--desktop")]
	[InlineData("--urls=http://0.0.0.0:0")]
	[InlineData("--data-dir")]
	[InlineData("--data-dir=")]
	[InlineData("pair", "--data-dir", "--owner")]
	public async Task UnknownOrIncompleteArgumentsAreRefused(params string[] args)
	{
		// Never the default data directory, should the arguments be accepted after all.
		string[] withDataDirectory = args is ["pair", ..]
			? ["pair", "--data-dir", DataDirectory, .. args[1..]]
			: ["--data-dir", DataDirectory, .. args];

		var run = await CommandRun.Start(withDataDirectory, Clock);

		Assert.Equal(2, run.ExitCode);
		Assert.Contains("fossegrim-server pair", run.Error);
	}

	[Fact]
	public async Task HelpPrintsUsage()
	{
		var run = await CommandRun.Start(["--help"], Clock);

		Assert.Equal(0, run.ExitCode);
		Assert.Contains("--data-dir", run.Output);
	}

	[Fact]
	public async Task HelpNamesInstallServiceAndThePortForTheFirewall()
	{
		var run = await CommandRun.Start(["--help"], Clock);

		Assert.Contains("fossegrim-server install-service", run.Output);
		Assert.Contains("TCP port", run.Output);
		Assert.Contains("firewall", run.Output);
	}

	[Fact]
	public void InstallServiceKeepsTheDataWhereServicesKeepIt()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The directory differs on other operating systems.");

		Assert.True(Configuration.CommandLine.TryParse(["install-service"], out var commandLine, out _));

		Assert.Contains("--Fossegrim:DataDir=/var/lib/fossegrim", commandLine.ConfigurationArguments);
	}

	[Fact]
	public async Task PairPrintsOperatorCode()
	{
		var server = StartServer();
		await server.Pair(server.PrintedCode());

		var run = await CommandRun.Start(["pair", "--data-dir", DataDirectory], Clock);

		Assert.Equal(0, run.ExitCode);
		var pairing = await server.Pair(InMemoryServer.CodeIn(run.Output));
		Assert.Equal(Contracts.DeviceRole.Operator, pairing.Role);
	}

	[Theory]
	[InlineData("pair", "--owner", "--data-dir")]
	[InlineData("pair", "--data-dir")]
	public async Task PairOwnerPrintsOwnerCode(params string[] args)
	{
		var server = StartServer();
		await server.Pair(server.PrintedCode());
		string[] commandLine = args.Contains("--owner") ? [.. args, DataDirectory] : [.. args, DataDirectory, "--owner"];

		var run = await CommandRun.Start(commandLine, Clock);

		Assert.Equal(0, run.ExitCode);
		var pairing = await server.Pair(InMemoryServer.CodeIn(run.Output));
		Assert.Equal(Contracts.DeviceRole.Owner, pairing.Role);
	}

	[Fact]
	public async Task FirstDeviceIsOwnerEvenWithOperatorCode()
	{
		var server = StartServer();
		var run = await CommandRun.Start(["pair", "--data-dir", DataDirectory], Clock);

		var pairing = await server.Pair(InMemoryServer.CodeIn(run.Output));

		Assert.Equal(Contracts.DeviceRole.Owner, pairing.Role);
	}

	[Fact]
	public async Task PairReplacesACodeThatWasInvalidated()
	{
		var server = StartServer();
		for (var i = 0; i < 2; i++)
		{
			await server.FailPairing(5);
			Clock.Advance(TimeSpan.FromMinutes(1));
		}

		var run = await CommandRun.Start(["pair", "--owner", "--data-dir", DataDirectory], Clock);

		await server.Pair(InMemoryServer.CodeIn(run.Output));
	}

	[Fact]
	public async Task PairFailsWhenTheServerNeverListened()
	{
		await CommandRun.Start(["--data-dir", DataDirectory, "--listen", "192.0.2.1:5443"], Clock);

		var run = await CommandRun.Start(["pair", "--data-dir", DataDirectory], Clock);

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("Start the server", run.Error);
	}

	[Fact]
	public async Task ServerRunsWithTheGivenDataDirectory()
	{
		var run = await CommandRun.Start(["--data-dir", DataDirectory, "--listen", "127.0.0.1:0"], Clock);

		Assert.Equal(0, run.ExitCode);
		Assert.True(File.Exists(Path.Combine(DataDirectory, "fossegrim.db")));
		Assert.NotEmpty(InMemoryServer.CodeIn(run.Output));
	}

	[Fact]
	public async Task PairWithoutServerDataFailsAndCreatesNothing()
	{
		var run = await CommandRun.Start(["pair", "--data-dir", DataDirectory], Clock);

		Assert.Equal(1, run.ExitCode);
		Assert.Contains(DataDirectory, run.Error);
		Assert.False(Directory.Exists(DataDirectory));
	}
}
