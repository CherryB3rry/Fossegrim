namespace Fossegrim.Core.Bots;

/// <summary>Port: keeps bots and their settings across restarts.</summary>
public interface IBotStore
{
	/// <summary>All bots, oldest first.</summary>
	IReadOnlyList<StoredBot> LoadAll();

	void Add(StoredBot bot, DateTimeOffset createdAt);

	void Save(StoredBot bot);
}

public sealed record StoredBot(Guid Id, BotSettings Settings);
