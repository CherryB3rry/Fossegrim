using System.Text.RegularExpressions;

namespace Fossegrim.Core.Media;

/// <summary>All media sources, in the order they are asked.</summary>
public sealed partial class MediaSources(IEnumerable<IMediaSource> sources)
{
	/// <summary>Longer queries are refused without asking any source.</summary>
	public const int MaxQueryLength = 2048;

	private readonly IReadOnlyList<IMediaSource> all = sources.ToList();

	/// <summary>
	/// The source that plays a query: for a link, the first source that accepts it; for a search term, the first source.
	/// </summary>
	internal Result<SourceOfQuery> Find(string query)
	{
		var trimmed = query.Trim();
		if (trimmed.Length is 0 or > MaxQueryLength)
			return Refusal.LinkNotAllowed;
		if (!IsLink(trimmed))
			return all.Count > 0 ? new SourceOfQuery(all[0], trimmed, IsSearch: true) : Refusal.LinkNotAllowed;
		if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var link)
			|| (link.Scheme != Uri.UriSchemeHttp && link.Scheme != Uri.UriSchemeHttps))
			return Refusal.LinkNotAllowed;
		foreach (var source in all)
			if (source.Accepts(link))
				return new SourceOfQuery(source, trimmed, IsSearch: false);
		return Refusal.LinkNotAllowed;
	}

	/// <summary>
	/// Whether a query is meant as a link: it begins with a scheme and <c>://</c>. Every other query is a search term,
	/// also one such as <c>javascript:alert(1)</c> or <c>/etc/passwd</c>, since it is only ever searched for.
	/// </summary>
	public static bool IsLink(string query) => LinkStart().IsMatch(query);

	/// <summary>The source that found a track; <c>null</c> when that source is gone.</summary>
	internal IMediaSource? Of(TrackInfo track) => all.FirstOrDefault(source => source.Id == track.Source);

	[GeneratedRegex("^[A-Za-z][A-Za-z0-9+.-]*://")]
	private static partial Regex LinkStart();
}

/// <param name="Query">The query as it is given to the source.</param>
/// <param name="IsSearch">Whether the query is a search term, of which only the first result is used.</param>
internal sealed record SourceOfQuery(IMediaSource Source, string Query, bool IsSearch);
