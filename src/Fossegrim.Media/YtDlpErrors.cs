using System.Text.RegularExpressions;

namespace Fossegrim.Media;

/// <summary>What yt-dlp writes when it is too old for YouTube.</summary>
internal static partial class YtDlpErrors
{
	private static readonly string[] TooOld =
	[
		// The end of every error yt-dlp did not expect, such as "No video formats found!" after YouTube changed.
		"Confirm you are on the latest version using",
		"challenge solving failed",
		"is older than 90 days",
		// Versions before 2025.11 do not know the option for the JavaScript runtime.
		"no such option: --js-runtimes",
	];

	public static bool MeanTooOld(string error) =>
		TooOld.Any(text => error.Contains(text, StringComparison.Ordinal)) || UnsupportedSolver().IsMatch(error);

	[GeneratedRegex(@"Challenge solver \S+ script version \S+ is not supported")]
	private static partial Regex UnsupportedSolver();
}
