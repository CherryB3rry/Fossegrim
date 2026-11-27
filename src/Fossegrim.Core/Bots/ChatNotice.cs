using Fossegrim.Core.Media;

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

	/// <summary>Nothing could be found for a link that was accepted at first.</summary>
	/// <param name="Reason">What the media source said.</param>
	public sealed record NotFound(string Link, string Reason) : ChatNotice;
}

/// <summary>Port: the words of the chat notices.</summary>
public interface IChatTexts
{
	string Format(ChatNotice notice);
}

/// <summary>Where the bot answers a request that came in by chat, now or later.</summary>
/// <param name="Answer">Where the request came from: private chat or the channel.</param>
/// <param name="Private">The requester alone, for errors.</param>
public sealed record ChatOrigin(ChatTarget Answer, ChatTarget Private)
{
	public static ChatOrigin Of(ChatMessage message) => new(message.Origin, message.Sender.Private);
}
