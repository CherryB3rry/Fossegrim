using System.Text;
using Fossegrim.Core.Bots;

namespace Fossegrim.Server.Storage;

/// <summary>One file per secret in the secrets folder.</summary>
internal sealed class FileBotSecretStore(SecretFiles files) : IBotSecretStore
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

	public void Remove(Guid bot) => Save(bot, new BotSecrets(null, null, null));

	private Secret? Read(Guid bot, string name) =>
		files.Read(FileName(bot, name)) is { } value ? new Secret(Encoding.UTF8.GetString(value)) : null;

	private void Write(Guid bot, string name, Secret? secret)
	{
		if (secret is null)
			files.Remove(FileName(bot, name));
		else
			files.Write(FileName(bot, name), Encoding.UTF8.GetBytes(secret.Reveal()));
	}

	private static string FileName(Guid bot, string name) => $"bot-{bot}-{name}";
}
