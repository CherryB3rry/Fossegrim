using System.Text.RegularExpressions;

namespace Fossegrim.TeamSpeak;

/// <summary>Chat text as TeamSpeak sends it, with its markup.</summary>
internal static partial class ChatText
{
	/// <summary>The most a server takes for a chat message.</summary>
	public const int MaxMessageLength = 1024;

	/// <summary>The most a server takes for the description of a client.</summary>
	public const int MaxDescriptionLength = 200;

	/// <summary>
	/// The text with each link instead of its markup. The TeamSpeak client marks every link it sees, so that
	/// <c>!play https://youtu.be/x</c> arrives as <c>!play [URL]https://youtu.be/x[/URL]</c>.
	/// </summary>
	public static string WithoutLinkMarkup(string text) =>
		LinkMarkup().Replace(text, match => match.Groups["target"].Success ? match.Groups["target"].Value : match.Groups["text"].Value);

	public static string Cut(string text, int length) => text.Length <= length ? text : text[..length];

	[GeneratedRegex(@"\[url(?:=(?<target>[^\]]*))?\](?<text>.*?)\[/url\]", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
	private static partial Regex LinkMarkup();
}
