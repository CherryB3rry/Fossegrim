using System.Runtime.InteropServices;

namespace Fossegrim.Media.Tools;

/// <summary>The server's own copy of yt-dlp.</summary>
/// <param name="Directory">Where the copy is kept, in the data directory.</param>
/// <param name="Asset">The name of the official program for this machine in a release; <c>null</c> when there is none.</param>
public sealed record ManagedYtDlp(string Directory, string? Asset)
{
	/// <summary>The copy; <c>null</c> when there is no official program for this machine.</summary>
	public string? File => Asset is null ? null : Path.Combine(Directory, Asset.EndsWith(".exe", StringComparison.Ordinal) ? "yt-dlp.exe" : "yt-dlp");

	public static ManagedYtDlp OnThisMachine(string directory) => new(directory, AssetFor(
		OperatingSystem.IsLinux() ? OSPlatform.Linux : OperatingSystem.IsWindows() ? OSPlatform.Windows
			: OperatingSystem.IsMacOS() ? OSPlatform.OSX : OSPlatform.Create("OTHER"),
		RuntimeInformation.OSArchitecture,
		RuntimeInformation.RuntimeIdentifier.Contains("musl", StringComparison.Ordinal)));

	/// <summary>The standalone programs of the official release, which need no Python. See the release files in yt-dlp's README.</summary>
	public static string? AssetFor(OSPlatform system, Architecture architecture, bool musl)
	{
		if (system == OSPlatform.Linux)
			return architecture switch
			{
				Architecture.X64 => musl ? "yt-dlp_musllinux" : "yt-dlp_linux",
				Architecture.Arm64 => musl ? "yt-dlp_musllinux_aarch64" : "yt-dlp_linux_aarch64",
				_ => null,
			};
		if (system == OSPlatform.Windows)
			return architecture switch
			{
				Architecture.X64 => "yt-dlp.exe",
				Architecture.Arm64 => "yt-dlp_arm64.exe",
				_ => null,
			};
		// One program for both.
		if (system == OSPlatform.OSX)
			return architecture is Architecture.X64 or Architecture.Arm64 ? "yt-dlp_macos" : null;
		return null;
	}
}
