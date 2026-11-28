namespace Fossegrim.Release.Tests;

/// <summary>The install guide in the root of the repository, which every package carries.</summary>
public sealed class InstallGuideTests
{
	private static readonly string Guide = File.ReadAllText(Path.Combine(Repository(), "INSTALL.md"));

	[Fact]
	public void ItNamesEveryDownloadAndHowToCheckIt()
	{
		Assert.All(Platform.All, platform => Assert.Contains($"fossegrim-<version>-{platform.Runtime}.", Guide));
		Assert.Contains("fossegrim-server-<version>-<system>", Guide);
		Assert.Contains("sha256sum --check --ignore-missing SHA256SUMS.txt", Guide);
	}

	[Fact]
	public void ItTellsHowToConfirmTheWarningForUnsignedBuilds()
	{
		Assert.Contains("**More info**, then **Run anyway**", Guide);
		Assert.Contains("**Open Anyway**", Guide);
		Assert.Contains("xattr -dr com.apple.quarantine /Applications/Fossegrim.app", Guide);
	}

	[Fact]
	public void ItCoversTheDesktopAndTheServer()
	{
		Assert.Contains("## On your PC", Guide);
		Assert.Contains("## On a server", Guide);
		Assert.Contains("install-service --listen 0.0.0.0:5443", Guide);
		Assert.Contains("### The firewall", Guide);
	}

	private static string Repository()
	{
		var directory = new DirectoryInfo(AppContext.BaseDirectory);
		while (!File.Exists(Path.Combine(directory.FullName, "Fossegrim.slnx")))
			directory = directory.Parent!;
		return directory.FullName;
	}
}
