using System.Net;
using System.Net.Sockets;

namespace Fossegrim.Server.Networking;

internal static class UrlHost
{
	/// <summary>An IP address as the host in a URL.</summary>
	public static string Of(IPAddress address) =>
		address.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{address}]" : address.ToString();
}
