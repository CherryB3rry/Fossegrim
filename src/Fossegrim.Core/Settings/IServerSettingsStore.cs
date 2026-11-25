namespace Fossegrim.Core.Settings;

/// <summary>Port: keeps the server settings across restarts.</summary>
public interface IServerSettingsStore
{
	ServerSettings Load();

	void Save(ServerSettings settings);
}
