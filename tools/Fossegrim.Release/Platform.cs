namespace Fossegrim.Release;

/// <summary>How the files of a download are packed.</summary>
internal enum Archive
{
	/// <summary>For Windows, which opens it without other programs.</summary>
	Zip,

	/// <summary>Keeps which files are programs.</summary>
	TarGz,
}

/// <summary>A platform of a release, and how its downloads look.</summary>
/// <param name="Runtime">The runtime identifier that dotnet publish takes.</param>
/// <param name="AppBundle">Whether the app is a Fossegrim.app bundle, as macOS expects it.</param>
internal sealed record Platform(string Runtime, Archive Archive, bool AppBundle)
{
	public static IReadOnlyList<Platform> All { get; } =
	[
		new("linux-x64", Archive.TarGz, AppBundle: false),
		new("linux-arm64", Archive.TarGz, AppBundle: false),
		new("win-x64", Archive.Zip, AppBundle: false),
		new("osx-x64", Archive.TarGz, AppBundle: true),
		new("osx-arm64", Archive.TarGz, AppBundle: true),
	];

	/// <exception cref="ArgumentException">A release has no such platform.</exception>
	public static Platform Of(string runtime) =>
		All.SingleOrDefault(platform => platform.Runtime == runtime)
		?? throw new ArgumentException(
			$"A release has no platform {runtime}; it has {string.Join(", ", All.Select(platform => platform.Runtime))}.");
}
