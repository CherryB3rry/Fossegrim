using System.Net;
using Fossegrim.Server.Installation;

namespace Fossegrim.Server.Tests;

public sealed class SystemdUnitTests
{
	private static readonly ServiceDefinition Example = new(
		"/opt/fossegrim/fossegrim-server", "/var/lib/fossegrim", IPEndPoint.Parse("0.0.0.0:5443"), "bot.example.net");

	// The example ships with the release for people who install by hand; it must not drift from what install-service writes.
	[Fact]
	public void ExampleUnitIsWhatInstallServiceWrites()
	{
		var example = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fossegrim.service"));

		Assert.Equal(Settings(SystemdUnit.Text(Example)), Settings(example));
	}

	[Fact]
	public void InstallGuideShipsWithTheProgramAndNamesThePortForTheFirewall()
	{
		var guide = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "INSTALL.md"));

		Assert.Contains("install-service --listen 0.0.0.0:5443 --public-address bot.example.net", guide);
		Assert.Contains("TCP port of `--listen`, 5443", guide);
		Assert.Contains("fossegrim.service", guide);
		Assert.Contains("ProtectHome=true", guide);
	}

	[Fact]
	public void SystemdCreatesADataDirectoryInVarLib()
	{
		var unit = SystemdUnit.Text(Example);

		Assert.Contains("StateDirectory=fossegrim", Settings(unit));
		Assert.DoesNotContain(Settings(unit), line => line.StartsWith("ReadWritePaths=", StringComparison.Ordinal));
	}

	// A single-file program unpacks its native libraries below $HOME unless told otherwise, and the home of the service
	// user may be missing, elsewhere, or hidden by ProtectHome.
	[Theory]
	[InlineData("/var/lib/fossegrim")]
	[InlineData("/srv/fossegrim")]
	public void NativeLibrariesAreUnpackedIntoACacheDirectoryOfTheService(string dataDirectory)
	{
		var unit = Settings(SystemdUnit.Text(Example with { DataDirectory = dataDirectory }));

		Assert.Contains("CacheDirectory=fossegrim", unit);
		Assert.Contains("Environment=DOTNET_BUNDLE_EXTRACT_BASE_DIR=/var/cache/fossegrim", unit);
	}

	[Fact]
	public void PortsBelow1024AreAllowedWithoutAdminRights()
	{
		var unit = SystemdUnit.Text(Example with { Listen = IPEndPoint.Parse("0.0.0.0:443") });

		Assert.Contains("AmbientCapabilities=CAP_NET_BIND_SERVICE", Settings(unit));
		Assert.Contains("CapabilityBoundingSet=CAP_NET_BIND_SERVICE", Settings(unit));
		Assert.Contains("User=fossegrim", Settings(unit));
	}

	[Fact]
	public void OtherPortsNeedNoCapabilities()
	{
		var unit = SystemdUnit.Text(Example);

		Assert.Contains("CapabilityBoundingSet=", Settings(unit));
		Assert.DoesNotContain(Settings(unit), line => line.StartsWith("AmbientCapabilities=", StringComparison.Ordinal));
	}

	private static string[] Settings(string unit) =>
	[
		.. unit.ReplaceLineEndings("\n").Split('\n')
			.Where(line => line.Length > 0 && !line.StartsWith('#')),
	];
}
