namespace Fossegrim.Core.Bots;

/// <summary>Everything that can be set on a bot. Never leaves the core, because it holds the secrets.</summary>
internal sealed record BotConfiguration(BotSettings Settings, BotSecrets Secrets)
{
	public BotConfigurationView View => new(
		Settings, Secrets.Identity is not null, Secrets.ServerPassword is not null, Secrets.ChannelPassword is not null);
}

/// <summary>The configuration of a bot as it may be shown: of each secret only whether it is set.</summary>
public sealed record BotConfigurationView(BotSettings Settings, bool HasIdentity, bool HasServerPassword, bool HasChannelPassword);
