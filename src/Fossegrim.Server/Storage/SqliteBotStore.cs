using Fossegrim.Core.Bots;
using Fossegrim.Core.Media;
using Microsoft.Data.Sqlite;

namespace Fossegrim.Server.Storage;

internal sealed class SqliteBotStore(Database database) : IBotStore
{
	public IReadOnlyList<StoredBot> LoadAll()
	{
		using var connection = database.Open();
		var queues = connection.ToList(
			"""
			SELECT bot_id, id, link, requester_id, requester_name, track_source, track_link, track_title, track_duration_ms
			FROM queue_items ORDER BY bot_id, position
			""",
			row => (Bot: row.GetGuid(0), Item: ReadItem(row)))
			.ToLookup(row => row.Bot, row => row.Item);
		var histories = connection.ToList(
			"SELECT bot_id, title, link, requester_name, played_at FROM history ORDER BY bot_id, id DESC",
			row => (Bot: row.GetGuid(0), Entry: new HistoryEntry(row.GetString(1), row.GetString(2), row.GetString(3),
				DateTimeOffset.FromUnixTimeMilliseconds(row.GetInt64(4)))))
			.ToLookup(row => row.Bot, row => row.Entry);
		return connection.ToList(
			"""
			SELECT id, server_address, nickname, channel, should_connect, last_channel
			FROM bots ORDER BY created_at, rowid
			""",
			row => new StoredBot(
				row.GetGuid(0),
				new BotSettings(row.GetString(1), row.GetString(2), row.IsDBNull(3) ? null : row.GetString(3)),
				new BotRuntime(row.GetBoolean(4), row.IsDBNull(5) ? null : row.GetString(5)),
				queues[row.GetGuid(0)].ToList(),
				histories[row.GetGuid(0)].ToList()));
	}

	public void SaveQueue(Guid bot, IReadOnlyList<QueueItem> queue)
	{
		using var connection = database.Open();
		using var transaction = connection.BeginTransaction();
		connection.Execute("DELETE FROM queue_items WHERE bot_id = $id", Id(bot));
		for (var position = 0; position < queue.Count; position++)
		{
			var item = queue[position];
			connection.Execute(
				"""
				INSERT INTO queue_items (id, bot_id, position, link, requester_id, requester_name,
					track_source, track_link, track_title, track_duration_ms)
				VALUES ($item, $id, $position, $link, $requesterId, $requesterName,
					$trackSource, $trackLink, $trackTitle, $trackDuration)
				""",
				[
					Id(bot),
					("$item", item.Id.ToString()),
					("$position", position),
					("$link", item.Link),
					("$requesterId", item.RequestedBy.Id),
					("$requesterName", item.RequestedBy.Name),
					("$trackSource", (object?)item.Track?.Source ?? DBNull.Value),
					("$trackLink", (object?)item.Track?.Link ?? DBNull.Value),
					("$trackTitle", (object?)item.Track?.Title ?? DBNull.Value),
					("$trackDuration", (object?)(long?)item.Track?.Duration?.TotalMilliseconds ?? DBNull.Value),
				]);
		}
		transaction.Commit();
	}

	public void AddToHistory(Guid bot, HistoryEntry entry)
	{
		using var connection = database.Open();
		using var transaction = connection.BeginTransaction();
		connection.Execute(
			"""
			INSERT INTO history (bot_id, title, link, requester_name, played_at)
			VALUES ($id, $title, $link, $requesterName, $playedAt)
			""",
			[
				Id(bot),
				("$title", entry.Title),
				("$link", entry.Link),
				("$requesterName", entry.RequestedBy),
				("$playedAt", entry.PlayedAt.ToUnixTimeMilliseconds()),
			]);
		connection.Execute(
			"""
			DELETE FROM history WHERE bot_id = $id AND id NOT IN (
				SELECT id FROM history WHERE bot_id = $id ORDER BY id DESC LIMIT $keep)
			""",
			[Id(bot), ("$keep", HistoryEntry.MaxEntries)]);
		transaction.Commit();
	}

	private static QueueItem ReadItem(SqliteDataReader row)
	{
		var track = row.IsDBNull(5)
			? null
			: new TrackInfo(row.GetString(5), row.GetString(6), row.GetString(7),
				row.IsDBNull(8) ? null : TimeSpan.FromMilliseconds(row.GetInt64(8)));
		return new QueueItem(row.GetGuid(1), row.GetString(2), new RequestedBy(row.GetString(3), row.GetString(4)), track);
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
