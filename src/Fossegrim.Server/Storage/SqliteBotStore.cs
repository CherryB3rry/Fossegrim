using Fossegrim.Core.Bots;

namespace Fossegrim.Server.Storage;

internal sealed class SqliteBotStore(Database database) : IBotStore
{
	public IReadOnlyList<StoredBot> LoadAll()
	{
		using var connection = database.Open();
		return connection.ToList(
			"""
			SELECT id, server_address, nickname, channel, should_connect, last_channel
			FROM bots ORDER BY created_at, rowid
			""",
			row => new StoredBot(
				row.GetGuid(0),
				new BotSettings(row.GetString(1), row.GetString(2), row.IsDBNull(3) ? null : row.GetString(3)),
				new BotRuntime(row.GetBoolean(4), row.IsDBNull(5) ? null : row.GetString(5))));
	}

	public void Add(StoredBot bot, DateTimeOffset createdAt)
	{
		using var connection = database.Open();
		connection.Execute(
			"""
			INSERT INTO bots (id, server_address, nickname, channel, should_connect, last_channel, created_at)
			VALUES ($id, $serverAddress, $nickname, $channel, $shouldConnect, $lastChannel, $createdAt)
			""",
			[Id(bot.Id), .. Columns(bot.Settings), .. Columns(bot.Runtime), ("$createdAt", createdAt.ToUnixTimeMilliseconds())]);
	}

	public void SaveSettings(Guid bot, BotSettings settings)
	{
		using var connection = database.Open();
		connection.Execute(
			"UPDATE bots SET server_address = $serverAddress, nickname = $nickname, channel = $channel WHERE id = $id",
			[Id(bot), .. Columns(settings)]);
	}

	public void SaveRuntime(Guid bot, BotRuntime runtime)
	{
		using var connection = database.Open();
		connection.Execute(
			"UPDATE bots SET should_connect = $shouldConnect, last_channel = $lastChannel WHERE id = $id",
			[Id(bot), .. Columns(runtime)]);
	}

	private static (string Name, object Value) Id(Guid bot) => ("$id", bot.ToString());

	private static (string Name, object Value)[] Columns(BotSettings settings) =>
	[
		("$serverAddress", settings.ServerAddress),
		("$nickname", settings.Nickname),
		("$channel", (object?)settings.Channel ?? DBNull.Value),
	];

	private static (string Name, object Value)[] Columns(BotRuntime runtime) =>
	[
		("$shouldConnect", runtime.ShouldConnect ? 1 : 0),
		("$lastChannel", (object?)runtime.LastChannel ?? DBNull.Value),
	];
}
