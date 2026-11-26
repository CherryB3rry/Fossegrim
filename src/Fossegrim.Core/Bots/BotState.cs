using System.Collections.Immutable;

namespace Fossegrim.Core.Bots;

/// <summary>What everyone who may see the bot can see of it.</summary>
/// <param name="Version">Grows with every change of the bot, including its settings.</param>
/// <param name="Queue">What plays after the current item, in this order.</param>
public sealed record BotState(Guid Id, long Version, string Nickname, BotConnection Connection, PlayerView Player,
	ImmutableList<QueueItem> Queue);

/// <param name="Reason">Why the bot is in this state, when that is not obvious.</param>
/// <param name="ChannelProblem">Why the bot is not in the channel of its settings, when it could not join it on connecting.</param>
public sealed record BotConnection(ConnectionState State, string? Reason = null, string? ChannelProblem = null);

public enum ConnectionState
{
	/// <summary>The bot is not supposed to be connected.</summary>
	Stopped,
	Connecting,
	Connected,

	/// <summary>The bot waits a little before it tries to connect again.</summary>
	Backoff,

	/// <summary>The bot waits for someone to connect it again.</summary>
	Failed,
}
