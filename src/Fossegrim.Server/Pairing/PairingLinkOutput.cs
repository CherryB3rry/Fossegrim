using Fossegrim.Core.Devices;
using Fossegrim.Server.Networking;
using Fossegrim.Server.Storage;

namespace Fossegrim.Server.Pairing;

/// <summary>Everything the app needs to reach this server and pair with it, in one link.</summary>
internal static class PairingLinkOutput
{
	public static void WritePairingLink(this ConsoleOutput console, ServerAddress address, DeviceRole role, string code)
	{
		console.WriteLine($"Pair a new {role} device with this link. It works once and expires in {PairingCode.Lifetime.TotalMinutes} minutes.");
		console.WriteLine($"  {PairingLink(address, code)}");
	}

	/// <summary>The link for a code that the running server hands out. It has saved where it is reachable.</summary>
	public static string PairingLink(this ServerAddressStore store, string code) => PairingLink(
		store.Load() ?? throw new InvalidOperationException("The address of the server is not known."), code);

	public static string PairingLink(ServerAddress address, string code)
	{
		var fingerprint = address.Fingerprint is { } value ? $"&fp=sha256:{value}" : "";
		return $"fossegrim://{address.Host}:{address.Port}/pair?code={code}{fingerprint}";
	}
}
