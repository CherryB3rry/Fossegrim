namespace Fossegrim.Core.Settings;

/// <summary>Port: changes how much the running server logs.</summary>
public interface ILogLevelSwitch
{
	void Set(ServerLogLevel level);
}
