using Fossegrim.App.Connection;
using Fossegrim.Contracts;

namespace Fossegrim.App.Pairing;

/// <summary>A server this device is paired with.</summary>
public sealed record PairedServer(ServerEndpoint Server, Guid DeviceId, DeviceRole Role, string Token)
{
	/// <summary>Never shows the token.</summary>
	public override string ToString() => $"{Server.BaseAddress} as {Role} device {DeviceId}";
}
