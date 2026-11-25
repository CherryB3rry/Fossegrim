using Fossegrim.Core.Bots;
using Microsoft.Extensions.Logging;

namespace Fossegrim.TeamSpeak;

public sealed class TeamSpeakConnectionFactory(ILoggerFactory loggers, TimeProvider time) : IVoiceConnectionFactory
{
	public IVoiceConnection Create() => new TeamSpeakConnection(loggers.CreateLogger<TeamSpeakConnection>(), time);
}
