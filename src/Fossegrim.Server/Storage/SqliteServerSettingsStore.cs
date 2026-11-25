using Fossegrim.Core.Settings;

namespace Fossegrim.Server.Storage;

internal sealed class SqliteServerSettingsStore(Database database) : IServerSettingsStore
{
	public ServerSettings Load()
	{
		using var connection = database.Open();
		return connection.SingleOrDefault(
			"SELECT network_access FROM server_settings",
			row => new ServerSettings(row.GetBoolean(0)))!;
	}

	public void Save(ServerSettings settings)
	{
		using var connection = database.Open();
		connection.Execute("UPDATE server_settings SET network_access = $networkAccess", ("$networkAccess", settings.NetworkAccess));
	}
}
