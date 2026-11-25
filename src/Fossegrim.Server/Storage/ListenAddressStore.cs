using System.Net;

namespace Fossegrim.Server.Storage;

/// <summary>Where the server listened last, so that the pair command prints a link that works.</summary>
internal sealed class ListenAddressStore(Database database)
{
	public IPEndPoint? Load()
	{
		using var connection = database.Open();
		return connection.SingleOrDefault(
			"SELECT listen_address FROM server_state WHERE listen_address IS NOT NULL",
			row => IPEndPoint.Parse(row.GetString(0)));
	}

	public void Save(IPEndPoint address)
	{
		using var connection = database.Open();
		connection.Execute("UPDATE server_state SET listen_address = $address", ("$address", address.ToString()));
	}
}
