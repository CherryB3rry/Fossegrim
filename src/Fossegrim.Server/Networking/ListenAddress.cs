using System.Net;
using Fossegrim.Core.Settings;
using Fossegrim.Server.Configuration;

namespace Fossegrim.Server.Networking;

/// <summary>Where this run of the server listens. Later changes of the settings only count for the next run.</summary>
internal sealed class ListenAddress(ServerOptions options, IServerSettingsStore settings)
{
	private readonly Lazy<IPEndPoint> endPoint = new(() => options.Listen
		?? new IPEndPoint(settings.Load().NetworkAccess ? IPAddress.Any : IPAddress.Loopback, ServerOptions.DefaultPort));

	public IPEndPoint EndPoint => endPoint.Value;

	/// <summary>Whether other machines can reach the server.</summary>
	public bool IsNetworkAccess => !IPAddress.IsLoopback(EndPoint.Address);

	/// <summary>Whether the address was given on start, so that the settings do not matter.</summary>
	public bool IsSetAtStart => options.Listen is not null;
}
