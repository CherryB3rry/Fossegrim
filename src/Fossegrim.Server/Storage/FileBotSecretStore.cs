using Fossegrim.Core.Bots;

namespace Fossegrim.Server.Storage;

/// <summary>One file per secret in the secrets folder.</summary>
internal sealed class FileBotSecretStore(DataDirectory directory) : IBotSecretStore
{
	public BotSecrets Load(Guid bot) => new(
		Read(bot, "identity"),
		Read(bot, "server-password"),
		Read(bot, "channel-password"));

	public void Save(Guid bot, BotSecrets secrets)
	{
		Write(bot, "identity", secrets.Identity);
		Write(bot, "server-password", secrets.ServerPassword);
		Write(bot, "channel-password", secrets.ChannelPassword);
	}

	private Secret? Read(Guid bot, string name) =>
		directory.ReadSecret(FileName(bot, name)) is { } value ? new Secret(value) : null;

	private void Write(Guid bot, string name, Secret? secret)
	{
		if (secret is null)
			directory.RemoveSecret(FileName(bot, name));
		else
			directory.WriteSecret(FileName(bot, name), secret.Reveal());
	}

	private static string FileName(Guid bot, string name) => $"bot-{bot}-{name}";
}
