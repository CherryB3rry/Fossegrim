using System.Diagnostics.CodeAnalysis;
using System.Web;

namespace Fossegrim.App.Connection;

/// <summary>
/// What the server prints to pair a device: <c>fossegrim://host:port/pair?code=K7QM-4XPA&amp;fp=sha256:…</c>.
/// A server on this machine prints no fingerprint.
/// </summary>
public sealed record PairingLink(ServerEndpoint Server, string Code)
{
	public static bool TryParse(string? text, [NotNullWhen(true)] out PairingLink? link)
	{
		link = null;
		if (!Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri)
			|| uri.Scheme != "fossegrim"
			|| uri.AbsolutePath != "/pair"
			|| uri.Host.Length == 0
			|| uri.UserInfo.Length != 0)
			return false;

		var query = HttpUtility.ParseQueryString(uri.Query);
		if (query["code"] is not { Length: > 0 } code)
			return false;
		var host = uri.HostNameType == UriHostNameType.IPv6 ? $"[{uri.DnsSafeHost}]" : uri.Host;
		var port = uri.IsDefaultPort || uri.Port < 0 ? ServerEndpoint.DefaultPort : uri.Port;

		if (query["fp"] is { } fp)
		{
			if (!Fingerprint.TryParse(fp, out var fingerprint))
				return false;
			link = new PairingLink(ServerEndpoint.Pinned(host, port, fingerprint), code);
			return true;
		}
		// Without a fingerprint nothing could tell the real server from another one.
		if (!ServerEndpoint.IsLoopback(host))
			return false;
		link = new PairingLink(ServerEndpoint.Local(host, port), code);
		return true;
	}
}
