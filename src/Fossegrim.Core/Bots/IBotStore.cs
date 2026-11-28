namespace Fossegrim.Core.Bots;

/// <summary>Port: keeps bots and their settings across restarts.</summary>
public interface IBotStore
{
	/// <summary>All bots, oldest first.</summary>
	IReadOnlyList<StoredBot> LoadAll();

	void Add(StoredBot bot, DateTimeOffset createdAt);

	void SaveSettings(Guid bot, BotSettings settings, ChatRoles roles);

	void SaveRuntime(Guid bot, BotRuntime runtime);

	/// <summary>Replaces the stored queue of the bot.</summary>
	void SaveQueue(Guid bot, IReadOnlyList<QueueItem> queue);

	/// <summary>Forgets the bot with everything kept of it. Nothing happens for a bot that is not there.</summary>
	void Remove(Guid bot);

	/// <summary>Keeps a played track, and drops what is older than the last <see cref="HistoryEntry.MaxEntries"/>.</summary>
	void AddToHistory(Guid bot, HistoryEntry entry);
}

/// <param name="Queue">The item that played when the server stopped comes first.</param>
/// <param name="History">The last played tracks, newest first.</param>
public sealed record StoredBot(Guid Id, BotSettings Settings, BotRuntime Runtime, IReadOnlyList<QueueItem> Queue,
	IReadOnlyList<HistoryEntry> History, ChatRoles Roles);

/// <summary>What a bot was doing, so that it can go on with it after a restart of the server.</summary>
/// <param name="ShouldConnect">Whether the bot is supposed to be connected.</param>
/// <param name="LastChannel">The channel someone moved the bot to, see <see cref="ConnectionSettings.LastChannel"/>.</param>
public sealed record BotRuntime(bool ShouldConnect, string? LastChannel)
{
	public static BotRuntime Stopped { get; } = new(false, null);
}
