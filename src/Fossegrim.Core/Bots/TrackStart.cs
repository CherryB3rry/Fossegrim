namespace Fossegrim.Core.Bots;

/// <summary>
/// One start of an item: a fresh stream, opened at a position. Messages carry it, so that the bot can tell what belongs
/// to the current start from what is left of one that was given up.
/// </summary>
/// <param name="From">Where in the track the audio begins.</param>
/// <param name="early">
/// The stream of the item, if it was got before; the start belongs to it from now on. <c>null</c> to get a fresh one.
/// </param>
internal sealed class TrackStart(QueueItem item, TimeSpan from, ItemStream? early = null)
{
	private readonly CancellationTokenSource cancellation = new();

	public QueueItem Item => item;

	public TimeSpan From => from;

	/// <summary>The stream that was got before, which the start tries first.</summary>
	public ItemStream? Early => early;

	/// <summary>Stops what is still being done for the start, such as yt-dlp and ffmpeg.</summary>
	public CancellationToken Cancelled => cancellation.Token;

	/// <summary>Does not wait for those who are told.</summary>
	public void Cancel()
	{
		_ = cancellation.CancelAsync();
		early?.Cancel();
	}
}
