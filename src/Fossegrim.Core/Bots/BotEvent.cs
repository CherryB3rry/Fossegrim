namespace Fossegrim.Core.Bots;

/// <summary>A change of a bot. Carries the full new state of its part and the state version the change led to.</summary>
public abstract record BotEvent
{
	private BotEvent() { }

	public abstract Guid BotId { get; }

	/// <summary>The <see cref="BotState.Version"/> right after the change.</summary>
	public abstract long Version { get; }

	/// <summary>The lowest role that may receive the event.</summary>
	public abstract RequesterRole Audience { get; }

	/// <summary>The connection state or the nickname changed. Carries the whole state, but only these parts are new.</summary>
	public sealed record StateChanged(BotState State) : BotEvent
	{
		public override Guid BotId => State.Id;

		public override long Version => State.Version;

		public override RequesterRole Audience => RequesterRole.Operator;
	}

	/// <summary>Items were added to the queue, removed from it or resolved.</summary>
	public sealed record QueueChanged(Guid BotId, long Version, IReadOnlyList<QueueItem> Queue) : BotEvent
	{
		public override Guid BotId { get; } = BotId;

		public override long Version { get; } = Version;

		public override RequesterRole Audience => RequesterRole.Operator;
	}

	/// <summary>The player changed its state or its current item.</summary>
	public sealed record NowPlayingChanged(Guid BotId, long Version, PlayerView Player) : BotEvent
	{
		public override Guid BotId { get; } = BotId;

		public override long Version { get; } = Version;

		public override RequesterRole Audience => RequesterRole.Operator;
	}

	/// <summary>The current item played on; nothing else of the player changed. Sent at most about once per second.</summary>
	public sealed record PositionChanged(Guid BotId, long Version, Guid Item, TimeSpan Position) : BotEvent
	{
		public override Guid BotId { get; } = BotId;

		public override long Version { get; } = Version;

		public override RequesterRole Audience => RequesterRole.Operator;
	}

	/// <summary>An item was skipped because it could not be played.</summary>
	/// <param name="Failure">Says why, without secrets.</param>
	public sealed record TrackSkipped(Guid BotId, long Version, QueueItem Item, Media.MediaFailure Failure) : BotEvent
	{
		public override Guid BotId { get; } = BotId;

		public override long Version { get; } = Version;

		public override RequesterRole Audience => RequesterRole.Operator;
	}

	/// <summary>Nothing could be played for an item, so it was removed from the queue.</summary>
	/// <param name="Failure">Says why, without secrets.</param>
	public sealed record NotResolved(Guid BotId, long Version, QueueItem Item, Media.MediaFailure Failure) : BotEvent
	{
		public override Guid BotId { get; } = BotId;

		public override long Version { get; } = Version;

		public override RequesterRole Audience => RequesterRole.Operator;
	}

	/// <summary>The bot was deleted. Nothing more is published about it.</summary>
	/// <param name="Version">After the version of its last change, so that whoever waits for a change hears of it.</param>
	public sealed record Deleted(Guid BotId, long Version) : BotEvent
	{
		public override Guid BotId { get; } = BotId;

		public override long Version { get; } = Version;

		public override RequesterRole Audience => RequesterRole.Operator;
	}

	/// <summary>The settings changed.</summary>
	public sealed record SettingsChanged(Guid BotId, long Version, BotConfigurationView Configuration) : BotEvent
	{
		public override Guid BotId { get; } = BotId;

		public override long Version { get; } = Version;

		public override RequesterRole Audience => RequesterRole.Owner;
	}
}
