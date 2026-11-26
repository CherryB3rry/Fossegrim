namespace Fossegrim.Core.Bots;

/// <summary>Port: hears about errors of bots that no caller can be told about.</summary>
public interface IBotErrorReport
{
	/// <summary>A message could not be handled. The bot starts again, or fails when that happens too often.</summary>
	void Crashed(Guid bot, Exception exception);

	/// <summary>What the bot is doing could not be stored, so after a restart of the server it may do something else.</summary>
	void RuntimeNotStored(Guid bot, Exception exception);
}
