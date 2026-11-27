namespace Fossegrim.App.Setup;

/// <summary>The pages of the setup wizard, in their order.</summary>
internal enum SetupStep
{
	/// <summary>Whether the server has the programs it plays with.</summary>
	Tools,

	/// <summary>The TeamSpeak server, the nickname and the channel of the bot.</summary>
	Server,

	/// <summary>A new identity for the bot, or one to import.</summary>
	Identity,
}
