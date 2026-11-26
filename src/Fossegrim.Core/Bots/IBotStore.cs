namespace Fossegrim.Core.Bots;

/// <summary>Port: keeps bots and their settings across restarts.</summary>
public interface IBotStore
{
	/// <summary>All bots, oldest first.</summary>
	IReadOnlyList<StoredBot> LoadAll();

	void Add(StoredBot bot, DateTimeOffset createdAt);

	void SaveSettings(Guid bot, BotSettings settings);

	void SaveRuntime(Guid bot, BotRuntime runtime);
}

public sealed record StoredBot(Guid Id, BotSettings Settings, BotRuntime Runtime);

/// <summary>What a bot was doing, so that it can go on with it after a restart of the server.</summary>
/// <param name="ShouldConnect">Whether the bot is supposed to be connected.</param>
/// <param name="LastChannel">The channel someone moved the bot to, see <see cref="ConnectionSettings.LastChannel"/>.</param>
public sealed record BotRuntime(bool ShouldConnect, string? LastChannel)
{
	public static BotRuntime Stopped { get; } = new(false, null);
}
