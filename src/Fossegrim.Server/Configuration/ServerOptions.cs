using System.Net;
using System.Net.Sockets;
using Fossegrim.Server.Networking;

namespace Fossegrim.Server.Configuration;

/// <summary>The settings the server needs before it starts. Everything else is in the database.</summary>
/// <param name="Listen"><c>null</c> when the server settings decide.</param>
/// <param name="PublicAddress">The host in pairing links when the server is reachable from the network, as in a URL.</param>
/// <param name="Desktop">
/// Whether the app started the server on the machine of its user, and pairs through a file in the data directory.
/// </param>
internal sealed record ServerOptions(string DataDirectory, IPEndPoint? Listen, string? PublicAddress, bool Desktop = false)
{
	public const string DataDirectoryKey = "Fossegrim:DataDir";
	public const string ListenKey = "Fossegrim:Listen";
	public const string PublicAddressKey = "Fossegrim:PublicAddress";
	public const string DesktopKey = "Fossegrim:Desktop";

	public const int DefaultPort = 5443;

	public static ServerOptions Read(IConfiguration configuration)
	{
		var dataDirectory = configuration[DataDirectoryKey] is { Length: > 0 } configured
			? configured
			: DefaultDataDirectory.Current()
				?? throw new CommandException("No data directory found for the current user. Set one with --data-dir.");
		return new ServerOptions(
			Path.GetFullPath(dataDirectory),
			ReadListen(configuration[ListenKey]),
			ReadPublicAddress(configuration[PublicAddressKey]),
			configuration.GetValue<bool>(DesktopKey));
	}

	private static IPEndPoint? ReadListen(string? configured)
	{
		if (string.IsNullOrEmpty(configured))
			return null;

		var endPoint = !HasIPv6Port(configured) && IPAddress.TryParse(configured, out var address) ? new IPEndPoint(address, DefaultPort)
			: IPEndPoint.TryParse(configured, out var parsed) ? parsed
			: null;
		if (endPoint is null || IsAbbreviated(endPoint.Address, configured))
			throw new CommandException($"'{configured}' is not an address to listen on. Example: 127.0.0.1:{DefaultPort}");
		return endPoint;
	}

	// .NET ignores the port of an IPv6 address when it reads it as an address without port.
	private static bool HasIPv6Port(string text) => text.Contains("]:", StringComparison.Ordinal);

	// .NET also reads a single number as an IPv4 address, so a port alone would become an address nobody meant.
	private static bool IsAbbreviated(IPAddress address, string text) =>
		address.AddressFamily == AddressFamily.InterNetwork && !text.StartsWith(address.ToString(), StringComparison.Ordinal);

	private static string? ReadPublicAddress(string? configured)
	{
		if (string.IsNullOrEmpty(configured))
			return null;
		if (!HasIPv6Port(configured) && IPAddress.TryParse(configured, out var address) && !IsAbbreviated(address, configured))
			return UrlHost.Of(address);
		if (Uri.CheckHostName(configured) == UriHostNameType.Dns)
			return configured;
		throw new CommandException(
			$"'{configured}' is not a public address. It is a domain or an IP address without port, for example bot.example.net");
	}
}
