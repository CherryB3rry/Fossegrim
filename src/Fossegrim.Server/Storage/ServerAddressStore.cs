using Fossegrim.Server.Networking;

namespace Fossegrim.Server.Storage;

/// <summary>Where the server was reachable last, so that the pair command prints a link that works.</summary>
internal sealed class ServerAddressStore(Database database)
{
	public ServerAddress? Load()
	{
		using var connection = database.Open();
		return connection.SingleOrDefault(
			"SELECT link_host, link_port, certificate_fingerprint FROM server_state WHERE link_host IS NOT NULL",
			row => new ServerAddress(row.GetString(0), row.GetInt32(1), row.IsDBNull(2) ? null : row.GetString(2)));
	}

	/// <summary>Until the server is started again, so that nobody gets a link to where it was reachable before.</summary>
	public void Forget()
	{
		using var connection = database.Open();
		connection.Execute("UPDATE server_state SET link_host = NULL, link_port = NULL, certificate_fingerprint = NULL");
	}

	public void Save(ServerAddress address)
	{
		using var connection = database.Open();
		connection.Execute(
			"UPDATE server_state SET link_host = $host, link_port = $port, certificate_fingerprint = $fingerprint",
			("$host", address.Host),
			("$port", address.Port),
			("$fingerprint", address.Fingerprint ?? (object)DBNull.Value));
	}
}
