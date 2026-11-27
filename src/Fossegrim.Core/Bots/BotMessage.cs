using Fossegrim.Core.Media;

namespace Fossegrim.Core.Bots;

/// <summary>What a bot handles one after the other.</summary>
internal abstract record BotMessage
{
	/// <summary>A caller that waits for an answer.</summary>
	public abstract record Command<T> : BotMessage
	{
		public TaskCompletionSource<T> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public override void Fail(Exception exception) => Reply.TrySetException(exception);
	}

	public sealed record Connect : Command<BotState>;

	public sealed record Disconnect : Command<BotState>;

	public sealed record Configure(Func<BotConfiguration, BotConfiguration> Change) : Command<BotConfiguration>;

	/// <summary>The changed configuration is stored.</summary>
	public sealed record Configured(BotConfiguration Configuration, Configure Command) : BotMessage;

	/// <summary>The attempt to connect was successful.</summary>
	public sealed record Connected(ConnectionAttempt Attempt, string? ChannelProblem) : BotMessage;

	/// <summary>Something happened to the connection that nobody asked for, or it could not be established.</summary>
	public sealed record ConnectionChanged(ConnectionAttempt Attempt, ConnectionEvent Change) : BotMessage;

	/// <summary>It is time for the next attempt to connect.</summary>
	public sealed record RetryDue(ConnectionAttempt Attempt) : BotMessage;

	/// <param name="Origin">Where to answer in chat; <c>null</c> for a request that did not come by chat.</param>
	public sealed record Enqueue(string Query, Requester By, ChatOrigin? Origin) : Command<Result<Guid>>;

	/// <summary>The media source found what an item stands for: one track, or the tracks of a playlist.</summary>
	/// <param name="Limit">How many tracks the media source was allowed to find.</param>
	public sealed record Resolved(Guid Item, IReadOnlyList<TrackInfo> Tracks, int Limit) : BotMessage;

	/// <summary>The media source found nothing for an item.</summary>
	public sealed record NotResolved(Guid Item, string Reason) : BotMessage;

	/// <summary>The audio of the item that is starting can be read.</summary>
	public sealed record StreamOpened(Guid Item, IAudioSource Source) : BotMessage;

	/// <summary>The item that is starting cannot be played.</summary>
	public sealed record StreamFailed(Guid Item, string Reason) : BotMessage;

	/// <summary>Something happened to what plays.</summary>
	public sealed record PlaybackChanged(PlaybackEvent Change) : BotMessage;

	/// <summary>The message could not be handled.</summary>
	public virtual void Fail(Exception exception) { }
}
