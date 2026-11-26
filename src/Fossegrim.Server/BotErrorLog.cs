using Fossegrim.Core.Bots;

namespace Fossegrim.Server;

internal sealed partial class BotErrorLog(ILogger<BotManager> logger) : IBotErrorReport
{
	public void Crashed(Guid bot, Exception exception) => LogCrashed(bot, exception);

	public void RuntimeNotStored(Guid bot, Exception exception) => LogRuntimeNotStored(bot, exception);

	[LoggerMessage(LogLevel.Error, "Bot {Bot} crashed")]
	private partial void LogCrashed(Guid bot, Exception exception);

	[LoggerMessage(LogLevel.Error, "Bot {Bot} could not store whether it is supposed to be connected")]
	private partial void LogRuntimeNotStored(Guid bot, Exception exception);
}
