using Fossegrim.Core.Settings;

namespace Fossegrim.Server.Storage;

internal sealed class SqliteServerSettingsStore(Database database) : IServerSettingsStore
{
	public ServerSettings Load()
	{
		using var connection = database.Open();
		return connection.SingleOrDefault(
			"SELECT network_access, log_level, yt_dlp_source, yt_dlp_path, yt_dlp_updates, deno_path FROM server_settings",
			row => new ServerSettings(
				row.GetBoolean(0),
				Enum.Parse<Core.Settings.ServerLogLevel>(row.GetString(1)),
				new ToolSettings(
					Enum.Parse<Core.Settings.YtDlpSource>(row.GetString(2)),
					row.IsDBNull(3) ? null : row.GetString(3),
					row.GetBoolean(4),
					row.IsDBNull(5) ? null : row.GetString(5))))!;
	}

	public void Save(ServerSettings settings)
	{
		using var connection = database.Open();
		connection.Execute(
			"""
			UPDATE server_settings SET network_access = $networkAccess, log_level = $logLevel, yt_dlp_source = $ytDlpSource,
				yt_dlp_path = $ytDlpPath, yt_dlp_updates = $ytDlpUpdates, deno_path = $denoPath
			""",
			("$networkAccess", settings.NetworkAccess),
			("$logLevel", settings.LogLevel.ToString()),
			("$ytDlpSource", settings.Tools.YtDlp.ToString()),
			("$ytDlpPath", (object?)settings.Tools.YtDlpPath ?? DBNull.Value),
			("$ytDlpUpdates", settings.Tools.YtDlpUpdates),
			("$denoPath", (object?)settings.Tools.DenoPath ?? DBNull.Value));
	}
}
