namespace Fossegrim.Core.Bots;

/// <summary>Port: keeps the secrets of bots across restarts, apart from everything else.</summary>
public interface IBotSecretStore
{
	BotSecrets Load(Guid bot);

	/// <summary>Replaces all secrets of the bot.</summary>
	void Save(Guid bot, BotSecrets secrets);

	/// <summary>Removes all secrets of the bot.</summary>
	void Remove(Guid bot);
}
