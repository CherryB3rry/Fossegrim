namespace Fossegrim.Core.Bots;

/// <summary>Everything that can be set on a bot. Never leaves the core, because it holds the secrets.</summary>
/// <param name="Roles">Who may control the bot in chat.</param>
internal sealed record BotConfiguration(BotSettings Settings, BotSecrets Secrets, ChatRoles Roles)
{
	public BotConfigurationView View => new(
		Settings, Secrets.Identity is not null, Secrets.ServerPassword is not null, Secrets.ChannelPassword is not null, Roles);

	/// <summary>
	/// The configuration with new settings. The passwords belong to one server, so on another server only those
	/// that are given again are kept.
	/// </summary>
	public BotConfiguration With(BotSettings settings, PasswordChanges passwords)
	{
		var secrets = settings.IsSameServer(Settings) ? Secrets : Secrets with { ServerPassword = null, ChannelPassword = null };
		return this with { Settings = settings, Secrets = secrets.With(passwords) };
	}
}

/// <summary>The configuration of a bot as it may be shown: of each secret only whether it is set.</summary>
public sealed record BotConfigurationView(BotSettings Settings, bool HasIdentity, bool HasServerPassword, bool HasChannelPassword,
	ChatRoles Roles);
