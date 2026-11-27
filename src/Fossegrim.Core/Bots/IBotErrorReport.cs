namespace Fossegrim.Core.Bots;

/// <summary>Port: hears about errors of bots that no caller can be told about.</summary>
public interface IBotErrorReport
{
	/// <summary>A message could not be handled. The bot starts again, or fails when that happens too often.</summary>
	void Crashed(Guid bot, Exception exception);

	/// <summary>What the bot is doing could not be stored, so after a restart of the server it may do something else.</summary>
	void RuntimeNotStored(Guid bot, Exception exception);

	/// <summary>The queue could not be stored, so after a restart of the server it may be older.</summary>
	void QueueNotStored(Guid bot, Exception exception);

	/// <summary>A played track could not be kept, so the history misses it.</summary>
	void HistoryNotStored(Guid bot, Exception exception);

	/// <summary>An item could not be played and was skipped.</summary>
	/// <param name="reason">Says why, without secrets.</param>
	void PlaybackFailed(Guid bot, string link, string reason);
}
