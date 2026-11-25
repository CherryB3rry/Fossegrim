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
	public sealed record Connected(ConnectionAttempt Attempt) : BotMessage;

	/// <summary>The connection could not be established or is gone.</summary>
	public sealed record ConnectionEnded(ConnectionAttempt Attempt, string Reason) : BotMessage;

	/// <summary>The message could not be handled.</summary>
	public virtual void Fail(Exception exception) { }
}
