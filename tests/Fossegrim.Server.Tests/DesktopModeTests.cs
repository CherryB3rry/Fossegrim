using System.Text.RegularExpressions;
using Fossegrim.Contracts;

namespace Fossegrim.Server.Tests;

/// <summary>The server that the app starts on the machine of its user, with <c>--desktop</c>.</summary>
public sealed partial class DesktopModeTests : ServerTest
{
	[Fact]
	public async Task StartWritesAnOwnerLinkForTheApp()
	{
		var first = StartServer();
		await first.Pair(first.PrintedCode());
		first.Dispose();

		var run = await CommandRun.Start(["--desktop", "--data-dir", DataDirectory], Clock);

		Assert.Equal(0, run.ExitCode);
		var link = OwnerLink();
		Assert.Matches(@"^fossegrim://127\.0\.0\.1:5443/pair\?code=[2-9A-HJKMNP-Z]{4}-[2-9A-HJKMNP-Z]{4}$", link);
		var server = StartServer();
		Assert.Equal(DeviceRole.Owner, (await server.Pair(CodeIn(link), "App")).Role);
	}

	[Fact]
	public void OnlyTheUserCanReadTheOwnerLink()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes");

		StartServer(desktop: true);

		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(OwnerLinkFile));
	}

	[Fact]
	public async Task EveryStartWritesAFreshOwnerCode()
	{
		var first = StartServer(desktop: true);
		await first.Pair(CodeIn(OwnerLink()));
		first.Dispose();
		File.Delete(OwnerLinkFile);

		var second = StartServer(desktop: true);

		var pairing = await second.Pair(CodeIn(OwnerLink()), "Reinstalled app");
		Assert.Equal(DeviceRole.Owner, pairing.Role);
	}

	[Fact]
	public void WithNetworkAccessTheLinkLeadsToThisMachineWithTheCertificate()
	{
		StartServer(listen: "0.0.0.0:6000", desktop: true);

		Assert.Matches(@"^fossegrim://127\.0\.0\.1:6000/pair\?code=[^&]+&fp=sha256:[0-9a-f]{64}$", OwnerLink());
	}

	[Fact]
	public void WithoutDesktopModeThereIsNoOwnerLink()
	{
		StartServer();

		Assert.False(File.Exists(OwnerLinkFile));
	}

	private string OwnerLinkFile => Path.Combine(DataDirectory, "owner-pairing-link");

	private string OwnerLink() => File.ReadAllText(OwnerLinkFile);

	private static string CodeIn(string link) => Code().Match(link).Groups[1].Value;

	[GeneratedRegex("code=([^&]+)")]
	private static partial Regex Code();
}
