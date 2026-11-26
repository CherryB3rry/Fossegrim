namespace Fossegrim.Core.Bots;

/// <summary>Where a bot keeps what has to survive a restart. Both may take their time.</summary>
/// <param name="Configuration">Stores a changed configuration.</param>
/// <param name="Runtime">Stores what the bot is doing. Never throws.</param>
internal sealed record BotStorage(Action<BotConfiguration> Configuration, Action<BotRuntime> Runtime);
