namespace Fossegrim.Core.Bots;

/// <summary>Where a bot keeps what has to survive a restart. Both may take their time.</summary>
internal interface IBotStorage
{
	void SaveConfiguration(BotConfiguration configuration);

	/// <summary>Stores what the bot is doing. Never throws.</summary>
	void SaveRuntime(BotRuntime runtime);
}
