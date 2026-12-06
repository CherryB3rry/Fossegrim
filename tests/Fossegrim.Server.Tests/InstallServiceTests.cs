using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Fossegrim.Server.Installation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fossegrim.Server.Tests;

/// <summary>
/// install-service against an operating system that only records what it is asked to do.
/// Starting the service starts the server in memory on the same data directory.
/// </summary>
public sealed class InstallServiceTests : ServerTest
{
	private const string Listen = "0.0.0.0:5443";
	private const string PublicAddress = "bot.example.net";

	private readonly FakeOperatingSystem system = new() { HasAdminRights = true };

	/// <summary>The server that runs as the service, if it runs.</summary>
	private InMemoryServer? service;

	private bool userExists;

	private bool serviceInstalled;

	/// <summary>Whether the service starts only after install-service has begun to wait for it.</summary>
	private bool startsLate;

	/// <summary>Where install-service tells the service to listen.</summary>
	private string listen = Listen;

	public InstallServiceTests()
	{
		system.Answer = line => line switch
		{
			"id -u fossegrim" => userExists ? new CommandResult(0, "973") : new CommandResult(1, "id: 'fossegrim': no such user"),
			"systemctl is-active --quiet fossegrim.service" => new CommandResult(service is null ? 3 : 0, ""),
			"sc.exe query Fossegrim" => serviceInstalled ? new CommandResult(0, "") : new CommandResult(1060, "The specified service does not exist"),
			_ => null,
		};
		system.OnCommand = line =>
		{
			switch (line)
			{
			case "systemctl enable --now fossegrim.service":
				StartService(PublicAddressIn(system.Files["/etc/systemd/system/fossegrim.service"]));
				break;
			case "sc.exe start Fossegrim":
				StartService(PublicAddress);
				break;
			case "systemctl stop fossegrim.service":
			case "powershell.exe -NoProfile -NonInteractive -Command 'Stop-Service -Name Fossegrim -ErrorAction Stop'":
				service?.Dispose();
				service = null;
				break;
			}
			if (line.StartsWith("useradd ", StringComparison.Ordinal))
				userExists = true;
			if (line.StartsWith("sc.exe create ", StringComparison.Ordinal))
				serviceInstalled = true;
		};
	}

	[Fact]
	public async Task PrintsALinkThatPairsTheFirstOwner()
	{
		var run = await Install();

		Assert.Equal(0, run.ExitCode);
		Assert.Contains($"fossegrim://{PublicAddress}:5443/pair?code=", run.Output);
		var pairing = await service!.Pair(InMemoryServer.CodeIn(run.Output));
		Assert.Equal(Contracts.DeviceRole.Owner, pairing.Role);
	}

	[Fact]
	public async Task CreatesAServiceUserAndStartsTheServiceWithAutostart()
	{
		// The unit holds Linux paths; the data directory of the test is a Windows path there, which systemd gets quoted.
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The data directory of the test is no Linux path.");
		await Install();

		Assert.Equal(
		[
			"id -u fossegrim",
			$"useradd --system --user-group --no-create-home --home-dir {DataDirectory} --shell /usr/sbin/nologin fossegrim",
			"systemctl is-active --quiet fossegrim.service",
			$"install -d -m 700 -o fossegrim -g fossegrim {DataDirectory}",
			"systemctl daemon-reload",
			"systemctl enable --now fossegrim.service",
		], system.Commands);
		Assert.Equal([("/home/admin/Downloads/fossegrim-server", "/opt/fossegrim/fossegrim-server")], system.Copies);
		var unit = system.Files["/etc/systemd/system/fossegrim.service"];
		Assert.Contains(
			$"ExecStart=/opt/fossegrim/fossegrim-server --data-dir {DataDirectory} --listen {Listen} --public-address {PublicAddress}\n",
			unit.ReplaceLineEndings("\n"));
		Assert.Contains("\nUser=fossegrim\n", unit.ReplaceLineEndings("\n"));
		Assert.Contains($"\nReadWritePaths={DataDirectory}\n", unit.ReplaceLineEndings("\n"));
		Assert.Contains("\nWantedBy=multi-user.target\n", unit.ReplaceLineEndings("\n"));
	}

	[Fact]
	public async Task NamesThePortForTheFirewall()
	{
		var run = await Install();

		Assert.Contains("TCP port 5443", run.Output);
		Assert.Contains("firewall", run.Output);
	}

	[Fact]
	public async Task ServiceOnLoopbackNeedsNoFirewall()
	{
		listen = "127.0.0.1:5443";

		var run = await Install();

		Assert.Equal(0, run.ExitCode);
		Assert.DoesNotContain("firewall", run.Output);
	}

	[Fact]
	public async Task RunningAgainKeepsUserAndDataAndRestartsTheService()
	{
		var first = await Install();
		var owner = await service!.Pair(InMemoryServer.CodeIn(first.Output));
		var commandsBefore = system.Commands.Count;

		var second = await Install();

		Assert.Equal(0, second.ExitCode);
		Assert.Equal(
		[
			"id -u fossegrim",
			"systemctl is-active --quiet fossegrim.service",
			"systemctl stop fossegrim.service",
			$"install -d -m 700 -o fossegrim -g fossegrim {DataDirectory}",
			"systemctl daemon-reload",
			"systemctl enable --now fossegrim.service",
		], system.Commands.Skip(commandsBefore));
		Assert.True(await service!.Accepts(owner.Token));
	}

	[Fact]
	public async Task RunningAgainPrintsALinkForAnOperatorOnceAnOwnerIsPaired()
	{
		var first = await Install();
		await service!.Pair(InMemoryServer.CodeIn(first.Output));

		var second = await Install();

		var pairing = await service!.Pair(InMemoryServer.CodeIn(second.Output));
		Assert.Equal(Contracts.DeviceRole.Operator, pairing.Role);
	}

	[Fact]
	public async Task LinkHasTheAddressOfTheNewInstallationEvenIfTheServiceTakesItsTime()
	{
		await Install();
		startsLate = true;

		var second = await Install(publicAddress: "new.example.net");

		Assert.Contains("fossegrim://new.example.net:5443/pair?code=", second.Output);
	}

	[Fact]
	public async Task InstallsAWindowsServiceOfAVirtualAccountWithAutostart()
	{
		OnWindows();

		var run = await Install();

		Assert.Equal(0, run.ExitCode);
		Assert.Equal(
		[
			"sc.exe query Fossegrim",
			$"sc.exe create Fossegrim binPath= '{WindowsServiceCommandLine}' start= auto obj= 'NT SERVICE\\Fossegrim' DisplayName= 'Fossegrim music bot'",
			"sc.exe description Fossegrim 'Music bot for TeamSpeak'",
			"sc.exe failure Fossegrim reset= 86400 actions= restart/5000/restart/5000/restart/5000",
			"sc.exe start Fossegrim",
		], system.Commands);
		Assert.Equal([(@"C:\Users\admin\Downloads\fossegrim-server.exe", @"C:\Program Files\Fossegrim\fossegrim-server.exe")],
			system.Copies);
		var pairing = await service!.Pair(InMemoryServer.CodeIn(run.Output));
		Assert.Equal(Contracts.DeviceRole.Owner, pairing.Role);
	}

	[Fact]
	public async Task RunningAgainOnWindowsStopsAndReconfiguresTheService()
	{
		OnWindows();
		await Install();
		var commandsBefore = system.Commands.Count;

		var run = await Install();

		Assert.Equal(0, run.ExitCode);
		Assert.Equal(
		[
			"sc.exe query Fossegrim",
			"powershell.exe -NoProfile -NonInteractive -Command 'Stop-Service -Name Fossegrim -ErrorAction Stop'",
			$"sc.exe config Fossegrim binPath= '{WindowsServiceCommandLine}' start= auto obj= 'NT SERVICE\\Fossegrim' DisplayName= 'Fossegrim music bot'",
			"sc.exe description Fossegrim 'Music bot for TeamSpeak'",
			"sc.exe failure Fossegrim reset= 86400 actions= restart/5000/restart/5000/restart/5000",
			"sc.exe start Fossegrim",
		], system.Commands.Skip(commandsBefore));
	}

	[Fact]
	public async Task QuotesTheDataDirectoryForSystemd()
	{
		// The unit holds Linux paths; the data directory of the test is a Windows path there, which systemd gets quoted.
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The data directory of the test is no Linux path.");
		var directory = Path.Combine(DataDirectory, "my data 100%");
		ServiceDoesNotStart();

		await Install(directory);

		var unit = system.Files["/etc/systemd/system/fossegrim.service"];
		Assert.Contains($"ExecStart=/opt/fossegrim/fossegrim-server --data-dir \"{directory.Replace("%", "%%")}\" --listen", unit);
		Assert.Contains($"ReadWritePaths=\"{directory.Replace("%", "%%")}\"", unit);
	}

	[Fact]
	public async Task QuotesTheDataDirectoryForWindows()
	{
		OnWindows();
		var directory = Path.Combine(DataDirectory, "my \"data\"");
		ServiceDoesNotStart();

		await Install(directory);

		Assert.Contains(system.Commands, line => line.Contains(
			$"binPath= '\"C:\\Program Files\\Fossegrim\\fossegrim-server.exe\" --data-dir \"{directory.Replace("\"", "\\\"")}\" --listen",
			StringComparison.Ordinal));
	}

	[Fact]
	public async Task NeedsAdminRights()
	{
		system.HasAdminRights = false;

		var run = await Install();

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("sudo", run.Error);
		Assert.Empty(system.Commands);
	}

	[Fact]
	public async Task NeedsTheProgramAsOneFile()
	{
		system.ProgramFile = null;

		var run = await Install();

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("single file", run.Error);
	}

	[Fact]
	public async Task RefusesOtherOperatingSystems()
	{
		system.Platform = OSPlatform.OSX;

		var run = await Install();

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("install-service supports", run.Error);
	}

	[Fact]
	public async Task RefusesAServiceUserWithAdminRights()
	{
		var answer = system.Answer;
		system.Answer = line => line == "id -u fossegrim" ? new CommandResult(0, "0\n") : answer(line);

		var run = await Install();

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("admin rights", run.Error);
		Assert.Equal(["id -u fossegrim"], system.Commands);
	}

	[Fact]
	public async Task StopsWhenACommandFails()
	{
		var answer = system.Answer;
		system.Answer = line => line.StartsWith("useradd ", StringComparison.Ordinal)
			? new CommandResult(9, "useradd: group fossegrim exists")
			: answer(line);

		var run = await Install();

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("useradd: group fossegrim exists", run.Error);
		Assert.DoesNotContain(system.Commands, line => line.StartsWith("systemctl", StringComparison.Ordinal));
	}

	[Fact]
	public async Task GivesUpWhenTheServiceDoesNotStart()
	{
		system.OnCommand = _ => { };
		var waiting = Clock.TimerStarts(ServiceInstaller.PollInterval);
		var install = Install();
		await waiting;

		Clock.Advance(ServiceInstaller.StartTimeout);
		var run = await install;

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("journalctl -u fossegrim.service", run.Error);
	}

	[Fact]
	public async Task DoesNotCopyTheProgramOntoItself()
	{
		system.ProgramFile = "/opt/fossegrim/fossegrim-server";

		var run = await Install();

		Assert.Equal(0, run.ExitCode);
		Assert.Empty(system.Copies);
	}

	private string WindowsServiceCommandLine =>
		$"\"C:\\Program Files\\Fossegrim\\fossegrim-server.exe\" --data-dir {DataDirectory} --listen {Listen} --public-address {PublicAddress}";

	/// <summary>The command that starts the service fails, so that install-service does not wait for it.</summary>
	private void ServiceDoesNotStart()
	{
		var answer = system.Answer;
		system.Answer = line => line is "systemctl enable --now fossegrim.service" or "sc.exe start Fossegrim"
			? new CommandResult(1, "Job failed")
			: answer(line);
	}

	private void OnWindows()
	{
		system.Platform = OSPlatform.Windows;
		system.ProgramFile = @"C:\Users\admin\Downloads\fossegrim-server.exe";
		system.InstalledProgramFile = @"C:\Program Files\Fossegrim\fossegrim-server.exe";
	}

	private void StartService(string publicAddress)
	{
		if (!startsLate)
		{
			service = StartServer(listen, publicAddress);
			return;
		}
		var waiting = Clock.TimerStarts(ServiceInstaller.PollInterval);
		_ = Task.Run(async () =>
		{
			await waiting;
			service = StartServer(listen, publicAddress);
			Clock.Advance(ServiceInstaller.PollInterval);
		}, TestContext.Current.CancellationToken);
	}

	private static string PublicAddressIn(string unit) =>
		Regex.Match(unit, @"--public-address (\S+)").Groups[1].Value;

	private Task<CommandRun> Install(string? dataDirectory = null, string publicAddress = PublicAddress) => CommandRun.Start(
		["install-service", "--data-dir", dataDirectory ?? DataDirectory, "--listen", listen, "--public-address", publicAddress],
		Clock,
		services => services.Replace(ServiceDescriptor.Singleton<IOperatingSystem>(system)));
}
