using System.Runtime.InteropServices;
using Fossegrim.Server.Configuration;
using Fossegrim.Server.Storage;

namespace Fossegrim.Server.Tests;

public sealed class DataDirectoryTests
{
	// The folders of other operating systems cannot be observed through the server, so this is tested directly.
	[Theory]
	[InlineData("LINUX", false, null, "/home/me/.local/share", "/home/me/.local/share/fossegrim")]
	[InlineData("LINUX", false, "/var/lib/fossegrim", "/home/me/.local/share", "/var/lib/fossegrim")]
	[InlineData("LINUX", false, "/var/lib/fossegrim:/var/lib/other", "/home/me/.local/share", "/var/lib/fossegrim")]
	[InlineData("WINDOWS", false, null, "C:/Users/me/AppData/Local", "C:/Users/me/AppData/Local/Fossegrim")]
	[InlineData("WINDOWS", true, null, "C:/Windows/Local", "C:/ProgramData/Fossegrim")]
	[InlineData("OSX", false, null, "/Users/me/Library/Application Support", "/Users/me/Library/Application Support/Fossegrim")]
	public void DefaultFollowsTheOperatingSystem(string platform, bool isWindowsService, string? stateDirectory,
		string localApplicationData, string expected)
	{
		var path = DefaultDataDirectory.For(new HostSystem(
			OSPlatform.Create(platform), isWindowsService, stateDirectory, localApplicationData, "C:/ProgramData"));

		Assert.Equal(expected, path?.Replace('\\', '/'));
	}

	[Fact]
	public void ThereIsNoDefaultWithoutAUserFolder()
	{
		Assert.Null(DefaultDataDirectory.For(new HostSystem(OSPlatform.Linux, false, null, "", "")));
	}

	// The permissions of Windows cannot be observed here, so what the administrators of a service may open is tested directly.
	[Fact]
	public void AdministratorsOfAWindowsServiceMayOpenAllButTheSecrets()
	{
		var directory = new DataDirectory(new ServerOptions("/var/lib/fossegrim", null, null));

		var shared = directory.PrivateEntries.Where(entry => entry.Administrators).Select(entry => entry.Path);
		var own = directory.PrivateEntries.Where(entry => !entry.Administrators).Select(entry => entry.Path);

		// pair and install-service read the database, which also holds the fingerprint of the certificate.
		Assert.Contains(directory.DatabaseFile, shared);
		Assert.Equal([directory.SecretsDirectory], own);
	}
}
