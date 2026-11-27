using Fossegrim.Core.Settings;

namespace Fossegrim.Server.Storage;

internal sealed class SqliteServerSettingsStore(Database database) : IServerSettingsStore
{
	public ServerSettings Load()
	{
		using var connection = database.Open();
		return connection.SingleOrDefault(
			"SELECT network_access, log_level, playlist_limit FROM server_settings",
			row => new ServerSettings(
				row.GetBoolean(0), Enum.Parse<Core.Settings.ServerLogLevel>(row.GetString(1)), row.GetInt32(2)))!;
	}

	public void Save(ServerSettings settings)
	{
		using var connection = database.Open();
		connection.Execute(
			"UPDATE server_settings SET network_access = $networkAccess, log_level = $logLevel, playlist_limit = $playlistLimit",
			("$networkAccess", settings.NetworkAccess),
			("$logLevel", settings.LogLevel.ToString()),
			("$playlistLimit", settings.PlaylistLimit));
	}
}
