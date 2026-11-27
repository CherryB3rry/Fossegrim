using System.Text.RegularExpressions;

namespace Fossegrim.Media;

/// <summary>What yt-dlp writes when it is too old for YouTube.</summary>
internal static partial class YtDlpErrors
{
	// Not "Confirm you are on the latest version": yt-dlp ends every error it did not expect with it, its own bugs too.
	private static readonly string[] TooOld =
	[
		"challenge solving failed",
		"is older than 90 days",
		// Versions before 2025.11 do not know the option for the JavaScript runtime, and fail on YouTube's player like this.
		"no such option: --js-runtimes",
		"nsig extraction failed",
		"Signature extraction failed",
	];

	public static bool MeanTooOld(string error) =>
		TooOld.Any(text => error.Contains(text, StringComparison.Ordinal)) || UnsupportedSolver().IsMatch(error);

	[GeneratedRegex(@"Challenge solver \S+ script version \S+ is not supported")]
	private static partial Regex UnsupportedSolver();
}
