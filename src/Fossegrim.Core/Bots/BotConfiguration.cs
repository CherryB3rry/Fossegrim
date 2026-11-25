namespace Fossegrim.Core.Bots;

/// <summary>Everything that can be set on a bot.</summary>
public sealed record BotConfiguration(BotSettings Settings, BotSecrets Secrets);
