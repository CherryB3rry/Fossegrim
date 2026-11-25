namespace Fossegrim.Server.Networking;

/// <summary>What a device needs to connect to this server.</summary>
/// <param name="Host">A domain or an IP address, as in a URL.</param>
/// <param name="Fingerprint">Of the certificate, as lower case hex. <c>null</c> for plain HTTP on loopback.</param>
internal sealed record ServerAddress(string Host, int Port, string? Fingerprint)
{
	public ServerAddress WithPublicAddress(string? host) =>
		Fingerprint is null || host is null ? this : this with { Host = host };
}
