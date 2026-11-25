using Fossegrim.Core.Bots;

namespace Fossegrim.Server.Storage;

internal sealed class SqliteBotStore(Database database) : IBotStore
{
	public IReadOnlyList<StoredBot> LoadAll()
	{
		using var connection = database.Open();
		return connection.ToList(
			"SELECT id, server_address, nickname, channel FROM bots ORDER BY created_at, rowid",
			row => new StoredBot(
				row.GetGuid(0),
				new BotSettings(row.GetString(1), row.GetString(2), row.IsDBNull(3) ? null : row.GetString(3))));
	}

	public void Add(StoredBot bot, DateTimeOffset createdAt)
	{
		using var connection = database.Open();
		connection.Execute(
			"""
			INSERT INTO bots (id, server_address, nickname, channel, created_at)
			VALUES ($id, $serverAddress, $nickname, $channel, $createdAt)
			""",
			[.. Columns(bot), ("$createdAt", createdAt.ToUnixTimeMilliseconds())]);
	}

	public void Save(StoredBot bot)
	{
		using var connection = database.Open();
		connection.Execute(
			"UPDATE bots SET server_address = $serverAddress, nickname = $nickname, channel = $channel WHERE id = $id",
			Columns(bot));
	}

	private static (string Name, object Value)[] Columns(StoredBot bot) =>
	[
		("$id", bot.Id.ToString()),
		("$serverAddress", bot.Settings.ServerAddress),
		("$nickname", bot.Settings.Nickname),
		("$channel", (object?)bot.Settings.Channel ?? DBNull.Value),
	];
}
