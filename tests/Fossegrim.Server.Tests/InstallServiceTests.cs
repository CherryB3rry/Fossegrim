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

	public InstallServiceTests()
	{
		system.Answer = line => line switch
		{
			"id -u fossegrim" => userExists ? new CommandResult(0, "973") : new CommandResult(1, "id: 'fossegrim': no such user"),
			"systemctl is-active --quiet fossegrim.service" => new CommandResult(service is null ? 3 : 0, ""),
			_ => null,
		};
		system.OnCommand = line =>
		{
			switch (line)
			{
			case "systemctl enable --now fossegrim.service":
				service = StartServer(Listen, PublicAddress);
				break;
			case "systemctl stop fossegrim.service":
				service?.Dispose();
				service = null;
				break;
			}
			if (line.StartsWith("useradd ", StringComparison.Ordinal))
				userExists = true;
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

	private Task<CommandRun> Install(params string[] options) => CommandRun.Start(
		["install-service", "--data-dir", DataDirectory, "--listen", Listen, "--public-address", PublicAddress, .. options],
		Clock,
		services => services.Replace(ServiceDescriptor.Singleton<IOperatingSystem>(system)));
}
