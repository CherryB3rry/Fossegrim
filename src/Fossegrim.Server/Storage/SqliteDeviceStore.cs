using Fossegrim.Core.Devices;
using Microsoft.Data.Sqlite;

namespace Fossegrim.Server.Storage;

internal sealed partial class SqliteDeviceStore(Database database, ILogger<SqliteDeviceStore> logger) : IDeviceStore
{
	public bool AnyDeviceEverPaired
	{
		get
		{
			using var connection = database.Open();
			return connection.Scalar<long>("SELECT any_device_ever_paired FROM server_state") != 0;
		}
	}

	public bool? AnyDeviceEverPairedIfReadable
	{
		get
		{
			try
			{
				return AnyDeviceEverPaired;
			}
			catch (SqliteException e)
			{
				LogUnreadable(e);
				return null;
			}
		}
	}

	public Device? FindDevice(string tokenHash)
	{
		using var connection = database.Open();
		return connection.SingleOrDefault(
			"SELECT id, name, role, created_at, last_seen FROM devices WHERE token_hash = $tokenHash", ReadDevice,
			("$tokenHash", tokenHash));
	}

	public Device? FindDevice(Guid id)
	{
		using var connection = database.Open();
		return connection.SingleOrDefault(
			"SELECT id, name, role, created_at, last_seen FROM devices WHERE id = $id", ReadDevice,
			("$id", id.ToString()));
	}

	public IReadOnlyList<Device> AllDevices()
	{
		using var connection = database.Open();
		return connection.ToList("SELECT id, name, role, created_at, last_seen FROM devices ORDER BY created_at, rowid", ReadDevice);
	}

	public bool UpdateDevice(Device device)
	{
		using var connection = database.Open();
		return connection.Execute(
			"UPDATE devices SET name = $name, role = $role WHERE id = $id",
			("$id", device.Id.ToString()),
			("$name", device.Name),
			("$role", device.Role.ToString())) == 1;
	}

	public bool RemoveDevice(Guid id)
	{
		using var connection = database.Open();
		return connection.Execute("DELETE FROM devices WHERE id = $id", ("$id", id.ToString())) == 1;
	}

	public bool UpdateLastSeen(Guid id, DateTimeOffset seen, DateTimeOffset staleAt)
	{
		using var connection = database.Open();
		return connection.Execute(
			"UPDATE devices SET last_seen = $seen WHERE id = $id AND last_seen <= $staleAt",
			("$id", id.ToString()),
			("$seen", seen.ToUnixTimeMilliseconds()),
			("$staleAt", staleAt.ToUnixTimeMilliseconds())) == 1;
	}

	public void AddCode(PairingCode code)
	{
		using var connection = database.Open();
		connection.Execute(
			"INSERT INTO pairing_codes (code_hash, role, expires_at, failures) VALUES ($hash, $role, $expiresAt, $failures)",
			("$hash", code.Hash),
			("$role", code.Role.ToString()),
			("$expiresAt", code.ExpiresAt.ToUnixTimeMilliseconds()),
			("$failures", code.Failures));
	}

	public PairingCode? FindCode(string codeHash)
	{
		using var connection = database.Open();
		return connection.SingleOrDefault(
			"SELECT code_hash, role, expires_at, failures FROM pairing_codes WHERE code_hash = $hash",
			row => new PairingCode(
				row.GetString(0),
				Enum.Parse<DeviceRole>(row.GetString(1)),
				DateTimeOffset.FromUnixTimeMilliseconds(row.GetInt64(2)),
				row.GetInt32(3)),
			("$hash", codeHash));
	}

	public void RemoveAllCodes()
	{
		using var connection = database.Open();
		connection.Execute("DELETE FROM pairing_codes");
	}

	public void RemoveExpiredCodes(DateTimeOffset now)
	{
		using var connection = database.Open();
		connection.Execute("DELETE FROM pairing_codes WHERE expires_at <= $now", ("$now", now.ToUnixTimeMilliseconds()));
	}

	public void CountFailureOnAllCodes()
	{
		using var connection = database.Open();
		connection.Execute("UPDATE pairing_codes SET failures = failures + 1");
	}

	public bool TryCompletePairing(string codeHash, Device device, string tokenHash)
	{
		using var connection = database.Open();
		using var transaction = connection.BeginTransaction(deferred: false);
		if (connection.Execute("DELETE FROM pairing_codes WHERE code_hash = $hash", ("$hash", codeHash)) == 0)
			return false;
		connection.Execute(
			"""
			INSERT INTO devices (id, name, role, token_hash, created_at, last_seen)
			VALUES ($id, $name, $role, $tokenHash, $createdAt, $lastSeen)
			""",
			("$id", device.Id.ToString()),
			("$name", device.Name),
			("$role", device.Role.ToString()),
			("$tokenHash", tokenHash),
			("$createdAt", device.CreatedAt.ToUnixTimeMilliseconds()),
			("$lastSeen", device.LastSeen.ToUnixTimeMilliseconds()));
		connection.Execute("UPDATE server_state SET any_device_ever_paired = 1");
		transaction.Commit();
		return true;
	}

	private static Device ReadDevice(SqliteDataReader row) => new(
		row.GetGuid(0),
		row.GetString(1),
		Enum.Parse<DeviceRole>(row.GetString(2)),
		DateTimeOffset.FromUnixTimeMilliseconds(row.GetInt64(3)),
		DateTimeOffset.FromUnixTimeMilliseconds(row.GetInt64(4)));

	[LoggerMessage(LogLevel.Error, "The database cannot be read")]
	private partial void LogUnreadable(Exception exception);
}
