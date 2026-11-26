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

	/// <summary>The connection state or the nickname changed.</summary>
	public sealed record StateChanged(BotState State) : BotEvent
	{
		public override Guid BotId => State.Id;

		public override long Version => State.Version;

		public override RequesterRole Audience => RequesterRole.Operator;
	}

	/// <summary>
	/// The settings changed. The configuration contains the secrets; whoever passes it on may only say whether they are set.
	/// </summary>
	public sealed record SettingsChanged(Guid BotId, long Version, BotConfiguration Configuration) : BotEvent
	{
		public override Guid BotId { get; } = BotId;

		public override long Version { get; } = Version;

		public override RequesterRole Audience => RequesterRole.Owner;
	}
}
