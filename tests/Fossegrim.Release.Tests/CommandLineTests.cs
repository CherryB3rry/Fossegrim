namespace Fossegrim.Release.Tests;

public sealed class CommandLineTests : IDisposable
{
	private readonly string repository = Directory.CreateTempSubdirectory("fossegrim-release-").FullName;

	public CommandLineTests()
	{
		FakePublisher.Write(repository, "version.txt", "1.2.3\n");
		FakePublisher.Write(repository, "Fossegrim.slnx", "<Solution/>");
		Directory.CreateDirectory(Path.Combine(repository, "tools", "Fossegrim.Release"));
	}

	[Fact]
	public void WithoutOptionsEveryPlatformIsBuiltIntoDist()
	{
		var options = CommandLine.Parse([], Path.Combine(repository, "tools", "Fossegrim.Release"));

		Assert.Equal(["linux-x64", "linux-arm64", "win-x64", "osx-x64", "osx-arm64"], options.Platforms.Select(platform => platform.Runtime));
		Assert.Equal(repository, options.Repository);
		Assert.Equal(Path.Combine(repository, "dist"), options.Output);
		Assert.Equal(Path.Combine(repository, "publish", "release"), options.Work);
	}

	[Fact]
	public void PlatformsAndTheOutputCanBeChosen()
	{
		var options = CommandLine.Parse(["--runtime", "win-x64", "--runtime", "osx-arm64", "--output", "elsewhere"], repository);

		Assert.Equal(["win-x64", "osx-arm64"], options.Platforms.Select(platform => platform.Runtime));
		Assert.Equal(Path.Combine(repository, "elsewhere"), options.Output);
	}

	[Theory]
	[InlineData("--runtime", "freebsd-x64")]
	[InlineData("--output")]
	[InlineData("--unknown")]
	public void WrongArgumentsAreRefused(params string[] arguments) =>
		Assert.Throws<ArgumentException>(() => CommandLine.Parse(arguments, repository));

	public void Dispose() => Directory.Delete(repository, recursive: true);
}
