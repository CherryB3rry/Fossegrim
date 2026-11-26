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

	/// <summary>The message could not be handled.</summary>
	public virtual void Fail(Exception exception) { }
}
