using System.Security.Cryptography;
using System.Xml.Linq;

namespace Fossegrim.Release.Tests;

public sealed class ReleaseTests : IDisposable
{
	private const UnixFileMode ProgramMode = (UnixFileMode)0b111_101_101;
	private const UnixFileMode DocumentMode = (UnixFileMode)0b110_100_100;

	private readonly string repository = Directory.CreateTempSubdirectory("fossegrim-release-").FullName;
	private readonly FakePublisher publisher = new();

	public ReleaseTests()
	{
		FakePublisher.Write(repository, "version.txt", "1.2.3-beta\n");
		FakePublisher.Write(repository, "INSTALL.md", "how to install");
		FakePublisher.Write(repository, "LICENSE", "the license");
		FakePublisher.Write(repository, "LICENSE_COMPLETE", "all licenses");
		FakePublisher.Write(repository, "NOTICE", "the notice");
	}

	private string Output => Path.Combine(repository, "dist");

	[Fact]
	public void TheServerOfAPlatformShipsAsOneProgramWithTheGuideTheUnitAndTheLicenses()
	{
		Build("linux-x64");

		var package = Packages.Read(Path.Combine(Output, "fossegrim-server-1.2.3-beta-linux-x64.tar.gz"));

		Assert.Equal(
			[
				"fossegrim-server-1.2.3-beta-linux-x64/INSTALL.md",
				"fossegrim-server-1.2.3-beta-linux-x64/LICENSE",
				"fossegrim-server-1.2.3-beta-linux-x64/LICENSE_COMPLETE",
				"fossegrim-server-1.2.3-beta-linux-x64/NOTICE",
				"fossegrim-server-1.2.3-beta-linux-x64/fossegrim-server",
				"fossegrim-server-1.2.3-beta-linux-x64/fossegrim.service",
			],
			package.Keys.Order(StringComparer.Ordinal));
		Assert.Equal(new Packages.Entry("server for linux-x64", ProgramMode), package["fossegrim-server-1.2.3-beta-linux-x64/fossegrim-server"]);
		Assert.Equal(new Packages.Entry("how to install", DocumentMode), package["fossegrim-server-1.2.3-beta-linux-x64/INSTALL.md"]);
	}

	[Fact]
	public void TheServerForWindowsShipsAsZip()
	{
		Build("win-x64");

		var package = Packages.Read(Path.Combine(Output, "fossegrim-server-1.2.3-beta-win-x64.zip"));

		Assert.Equal("server for win-x64", package["fossegrim-server-1.2.3-beta-win-x64/fossegrim-server.exe"].Content);
		Assert.Equal("the notice", package["fossegrim-server-1.2.3-beta-win-x64/NOTICE"].Content);
	}

	[Fact]
	public void TheAppOfAPlatformShipsWithItsServerInTheFolderServer()
	{
		Build("linux-arm64");

		var package = Packages.Read(Path.Combine(Output, "fossegrim-1.2.3-beta-linux-arm64.tar.gz"));

		Assert.Equal(
			[
				"fossegrim-1.2.3-beta-linux-arm64/INSTALL.md",
				"fossegrim-1.2.3-beta-linux-arm64/LICENSE",
				"fossegrim-1.2.3-beta-linux-arm64/LICENSE_COMPLETE",
				"fossegrim-1.2.3-beta-linux-arm64/NOTICE",
				"fossegrim-1.2.3-beta-linux-arm64/fossegrim",
				"fossegrim-1.2.3-beta-linux-arm64/server/INSTALL.md",
				"fossegrim-1.2.3-beta-linux-arm64/server/fossegrim-server",
				"fossegrim-1.2.3-beta-linux-arm64/server/fossegrim.service",
			],
			package.Keys.Order(StringComparer.Ordinal));
		Assert.Equal(new Packages.Entry("app for linux-arm64", ProgramMode), package["fossegrim-1.2.3-beta-linux-arm64/fossegrim"]);
		Assert.Equal(new Packages.Entry("server for linux-arm64", ProgramMode), package["fossegrim-1.2.3-beta-linux-arm64/server/fossegrim-server"]);
	}

	[Fact]
	public void TheAppForWindowsShipsAsZip()
	{
		Build("win-x64");

		var package = Packages.Read(Path.Combine(Output, "fossegrim-1.2.3-beta-win-x64.zip"));

		Assert.Equal("app for win-x64", package["fossegrim-1.2.3-beta-win-x64/fossegrim.exe"].Content);
		Assert.Equal("server for win-x64", package["fossegrim-1.2.3-beta-win-x64/server/fossegrim-server.exe"].Content);
	}

	[Fact]
	public void TheAppForMacOSIsAnAppBundleWithItsServerInside()
	{
		Build("osx-arm64");

		var package = Packages.Read(Path.Combine(Output, "fossegrim-1.2.3-beta-osx-arm64.tar.gz"));

		Assert.Equal(
			[
				"fossegrim-1.2.3-beta-osx-arm64/Fossegrim.app/Contents/Info.plist",
				"fossegrim-1.2.3-beta-osx-arm64/Fossegrim.app/Contents/MacOS/fossegrim",
				"fossegrim-1.2.3-beta-osx-arm64/Fossegrim.app/Contents/MacOS/server/INSTALL.md",
				"fossegrim-1.2.3-beta-osx-arm64/Fossegrim.app/Contents/MacOS/server/fossegrim-server",
				"fossegrim-1.2.3-beta-osx-arm64/Fossegrim.app/Contents/MacOS/server/fossegrim.service",
				"fossegrim-1.2.3-beta-osx-arm64/INSTALL.md",
				"fossegrim-1.2.3-beta-osx-arm64/LICENSE",
				"fossegrim-1.2.3-beta-osx-arm64/LICENSE_COMPLETE",
				"fossegrim-1.2.3-beta-osx-arm64/NOTICE",
			],
			package.Keys.Order(StringComparer.Ordinal));
		Assert.Equal(ProgramMode, package["fossegrim-1.2.3-beta-osx-arm64/Fossegrim.app/Contents/MacOS/fossegrim"].Mode);
		Assert.Equal(ProgramMode, package["fossegrim-1.2.3-beta-osx-arm64/Fossegrim.app/Contents/MacOS/server/fossegrim-server"].Mode);

		var info = InfoPlist(package["fossegrim-1.2.3-beta-osx-arm64/Fossegrim.app/Contents/Info.plist"].Content);
		Assert.Equal("fossegrim", info["CFBundleExecutable"]);
		Assert.Equal("Fossegrim", info["CFBundleName"]);
		Assert.Equal("APPL", info["CFBundlePackageType"]);
		Assert.Equal("1.2.3", info["CFBundleShortVersionString"]);
		Assert.Equal("1.2.3", info["CFBundleVersion"]);
	}

	[Fact]
	public void TheServerForMacOSIsAProgramForTheTerminal()
	{
		Build("osx-x64");

		var package = Packages.Read(Path.Combine(Output, "fossegrim-server-1.2.3-beta-osx-x64.tar.gz"));

		Assert.Equal(new Packages.Entry("server for osx-x64", ProgramMode), package["fossegrim-server-1.2.3-beta-osx-x64/fossegrim-server"]);
	}

	[Fact]
	public void FilesOfAnEarlierBuildAreNotPacked()
	{
		FakePublisher.Write(Path.Combine(repository, "publish", "linux-x64"), "server/removed.dll", "from an older version");

		Build("linux-x64");

		var package = Packages.Read(Path.Combine(Output, "fossegrim-server-1.2.3-beta-linux-x64.tar.gz"));
		Assert.DoesNotContain("fossegrim-server-1.2.3-beta-linux-x64/removed.dll", package.Keys);
	}

	// The file can be checked with sha256sum -c SHA256SUMS.txt.
	[Fact]
	public void AChecksumFileListsTheSha256OfEveryPackage()
	{
		Build("linux-x64", "win-x64");

		var lines = File.ReadAllLines(Path.Combine(Output, "SHA256SUMS.txt"));

		Assert.Equal(
			[
				"fossegrim-1.2.3-beta-linux-x64.tar.gz",
				"fossegrim-1.2.3-beta-win-x64.zip",
				"fossegrim-server-1.2.3-beta-linux-x64.tar.gz",
				"fossegrim-server-1.2.3-beta-win-x64.zip",
			],
			lines.Select(line => line[66..]));
		Assert.All(lines, line =>
		{
			Assert.Equal("  ", line[64..66]);
			var actual = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(Output, line[66..]))));
			Assert.Equal(actual, line[..64]);
		});
	}

	// The string values of the property list, by key.
	private static Dictionary<string, string> InfoPlist(string plist)
	{
		var values = XDocument.Parse(plist).Root!.Element("dict")!.Elements().ToList();
		return Enumerable.Range(0, values.Count / 2)
			.Where(i => values[(2 * i) + 1].Name == "string")
			.ToDictionary(i => values[2 * i].Value, i => values[(2 * i) + 1].Value);
	}

	private IReadOnlyList<string> Build(params string[] runtimes) =>
		Release.Build(new ReleaseOptions(repository, Output, Path.Combine(repository, "publish"), [.. runtimes.Select(Platform.Of)]), publisher);

	public void Dispose() => Directory.Delete(repository, recursive: true);
}
