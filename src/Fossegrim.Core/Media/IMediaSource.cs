namespace Fossegrim.Core.Media;

/// <summary>
/// Port: one place music comes from, such as YouTube. The core asks the first source that accepts a link, and the
/// first source of all for a search term.
/// </summary>
public interface IMediaSource
{
	/// <summary>Stays the same across versions, because stored tracks name their source by it.</summary>
	string Id { get; }

	/// <summary>Whether the link points to a host of this source. Every other link is refused.</summary>
	bool Accepts(Uri link);

	/// <summary>
	/// The tracks a query stands for, at most <paramref name="maxItems"/>: one for a link to a track, those of a playlist,
	/// or the first results of a search term. Takes its time.
	/// </summary>
	/// <param name="query">A link the source accepts, or a search term (see <see cref="MediaSources.IsLink"/>).</param>
	/// <exception cref="MediaException">Nothing could be found, or the source did not answer in time.</exception>
	Task<IReadOnlyList<TrackInfo>> ResolveAsync(string query, int maxItems, CancellationToken cancellationToken);

	/// <summary>Where the audio of a track can be read right now. Called right before it plays, since such addresses expire.</summary>
	/// <exception cref="MediaException">The track cannot be played.</exception>
	Task<StreamInfo> GetStreamAsync(TrackInfo track, CancellationToken cancellationToken);
}

/// <summary>What is known of a track before it plays.</summary>
/// <param name="Source">The <see cref="IMediaSource.Id"/> of the source that found it.</param>
/// <param name="Link">The page of the track, from which its stream is found again.</param>
/// <param name="Duration"><c>null</c> when it is not known, as for live streams.</param>
public sealed record TrackInfo(string Source, string Link, string Title, TimeSpan? Duration);

/// <summary>Where the audio of a track can be read for a short while.</summary>
public sealed record StreamInfo(Uri Url);

/// <summary>A media source or the audio of a track failed. The message says why and can be shown to users.</summary>
public sealed class MediaException(string message, Exception? inner = null) : Exception(message, inner);
