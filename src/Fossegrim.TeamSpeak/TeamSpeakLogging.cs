using Microsoft.Extensions.Logging;
using TSLib;

namespace Fossegrim.TeamSpeak;

/// <summary>
/// Sends the logs of TSLib to the logging of the server. TSLib has one logging for the whole process, so the last server
/// that starts gets them.
/// </summary>
public sealed class TeamSpeakLogging(ILoggerFactory loggers) : IDisposable
{
	public void Start() => TsLogging.LoggerFactory = loggers;

	public void Dispose()
	{
		if (ReferenceEquals(TsLogging.LoggerFactory, loggers))
			TsLogging.LoggerFactory = null;
	}
}
