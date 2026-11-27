using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;

namespace Fossegrim.App.Connection;

/// <summary>
/// How the app reaches a server. A server on this machine speaks plain HTTP, which never leaves the machine; every
/// other server speaks HTTPS with the certificate that was pinned when pairing.
/// </summary>
/// <param name="Pin"><c>null</c> exactly for plain HTTP.</param>
public sealed record ServerEndpoint
{
	/// <summary>The port of the server unless it was started with another.</summary>
	public const int DefaultPort = 5443;

	private ServerEndpoint(Uri baseAddress, Fingerprint? pin)
	{
		BaseAddress = baseAddress;
		Pin = pin;
	}

	public Uri BaseAddress { get; }

	public Fingerprint? Pin { get; }

	public string Host => BaseAddress.Host;

	public int Port => BaseAddress.Port;

	/// <summary>Whether this address is on this machine, where the server does not use TLS.</summary>
	public static bool IsLoopback(string host) =>
		host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
		|| (IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address));

	/// <summary>A server on this machine, without TLS.</summary>
	public static ServerEndpoint Local(string host, int port)
	{
		if (!IsLoopback(host))
			throw new ArgumentException($"{host} is not on this machine, so it needs TLS.", nameof(host));
		return new ServerEndpoint(Address("http", host, port), null);
	}

	/// <summary>A server with TLS whose certificate has this fingerprint.</summary>
	public static ServerEndpoint Pinned(string host, int port, Fingerprint pin) => new(Address("https", host, port), pin);

	/// <summary>Reads <c>host</c> or <c>host:port</c> as a user types it, with IPv6 addresses in brackets.</summary>
	/// <param name="host">The host as a URL writes it.</param>
	public static bool TryParseAddress(string? text, [NotNullWhen(true)] out string? host, out int port)
	{
		host = null;
		port = 0;
		text = text?.Trim();
		if (string.IsNullOrEmpty(text) || text.Contains('/') || text.Contains('@') || text.Contains('?') || text.Contains('#'))
			return false;
		// A bare IPv6 address without brackets.
		if (text.Count(c => c == ':') > 1 && !text.StartsWith('[') && IPAddress.TryParse(text, out _))
			text = $"[{text}]";
		if (!Uri.TryCreate($"fossegrim://{text}", UriKind.Absolute, out var uri) || uri.Host.Length == 0)
			return false;
		host = uri.HostNameType == UriHostNameType.IPv6 ? $"[{uri.DnsSafeHost}]" : uri.Host;
		port = uri.IsDefaultPort || uri.Port < 0 ? DefaultPort : uri.Port;
		return true;
	}

	private static Uri Address(string scheme, string host, int port) =>
		new(string.Create(CultureInfo.InvariantCulture, $"{scheme}://{host}:{port}/"));
}
