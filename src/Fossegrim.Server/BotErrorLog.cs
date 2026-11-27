using Fossegrim.Core.Bots;

namespace Fossegrim.Server;

internal sealed partial class BotErrorLog(ILogger<BotManager> logger) : IBotErrorReport
{
	public void Crashed(Guid bot, Exception exception) => LogCrashed(bot, exception);

	public void RuntimeNotStored(Guid bot, Exception exception) => LogRuntimeNotStored(bot, exception);

	public void QueueNotStored(Guid bot, Exception exception) => LogQueueNotStored(bot, exception);

	public void HistoryNotStored(Guid bot, Exception exception) => LogHistoryNotStored(bot, exception);

	public void PlaybackFailed(Guid bot, string link, string reason) => LogPlaybackFailed(bot, link, reason);

	[LoggerMessage(LogLevel.Error, "Bot {Bot} crashed")]
	private partial void LogCrashed(Guid bot, Exception exception);

	[LoggerMessage(LogLevel.Error, "Bot {Bot} could not store whether it is supposed to be connected")]
	private partial void LogRuntimeNotStored(Guid bot, Exception exception);

	[LoggerMessage(LogLevel.Error, "Bot {Bot} could not store its queue")]
	private partial void LogQueueNotStored(Guid bot, Exception exception);

	[LoggerMessage(LogLevel.Error, "Bot {Bot} could not keep a played track in its history")]
	private partial void LogHistoryNotStored(Guid bot, Exception exception);

	[LoggerMessage(LogLevel.Warning, "Bot {Bot} skipped {Link}: {Reason}")]
	private partial void LogPlaybackFailed(Guid bot, string link, string reason);
}
