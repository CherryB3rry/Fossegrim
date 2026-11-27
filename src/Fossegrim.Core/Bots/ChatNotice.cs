using Fossegrim.Core.Media;
using Fossegrim.Core.Settings;

namespace Fossegrim.Core.Bots;

/// <summary>What the bot tells users in chat. The words come from <see cref="IChatTexts"/>.</summary>
public abstract record ChatNotice
{
	private ChatNotice() { }

	/// <param name="Position">1 for the item that plays next.</param>
	public sealed record Added(TrackInfo Track, int Position) : ChatNotice;

	/// <summary>The tracks of a playlist were added.</summary>
	/// <param name="Limit">How many tracks a playlist adds at most.</param>
	public sealed record PlaylistAdded(int Count, int Limit) : ChatNotice;

	/// <param name="RequestedBy">The name of whoever asked for it.</param>
	public sealed record NowPlaying(TrackInfo Track, string RequestedBy) : ChatNotice;

	/// <summary>A request was not done.</summary>
	public sealed record Refused(Refusal Reason) : ChatNotice;

	/// <summary>Nothing could be found for a link or search that was accepted at first.</summary>
	public sealed record NotFound(string Link, MediaFailure Failure) : ChatNotice;

	/// <summary>A track was skipped because it could not be played.</summary>
	public sealed record TrackFailed(TrackInfo Track, MediaFailure Failure) : ChatNotice;

	/// <summary>What plays now, or that nothing does.</summary>
	public sealed record Current(PlayerView Player) : ChatNotice;

	/// <summary>The start of the queue.</summary>
	/// <param name="Next">The items that play next, in this order.</param>
	/// <param name="Total">How many items the whole queue has.</param>
	public sealed record Queue(IReadOnlyList<QueueItem> Next, int Total) : ChatNotice;

	/// <summary>The chat commands.</summary>
	public sealed record Help : ChatNotice;

	/// <summary>How <c>!play</c> is used, for one that names nothing to play.</summary>
	public sealed record PlayUsage : ChatNotice;

	/// <summary>The player was paused as asked.</summary>
	public sealed record Paused : ChatNotice;

	/// <summary>The player plays again, or starts the queue, as asked.</summary>
	public sealed record Resumed : ChatNotice;

	/// <summary>The player was stopped as asked.</summary>
	public sealed record Stopped : ChatNotice;

	public sealed record VolumeSet(int Volume) : ChatNotice;

	/// <summary>The item was taken out of the queue as asked.</summary>
	public sealed record Removed(QueueItem Item) : ChatNotice;

	/// <summary>The item was skipped as asked.</summary>
	public sealed record Skipped(QueueItem Item) : ChatNotice;
}

/// <summary>Port: the words of the chat notices.</summary>
public interface IChatTexts
{
	string Format(ChatNotice notice, Language language);
}

/// <summary>Where the bot answers a request that came in by chat, now or later.</summary>
/// <param name="Answer">Where the request came from: private chat or the channel.</param>
/// <param name="Private">The requester alone, for errors.</param>
public sealed record ChatOrigin(ChatTarget Answer, ChatTarget Private)
{
	public static ChatOrigin Of(ChatMessage message) => new(message.Origin, message.Sender.Private);
}
