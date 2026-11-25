using Fossegrim.Core.Devices;
using Fossegrim.Server.Networking;

namespace Fossegrim.Server.Pairing;

/// <summary>Everything the app needs to reach this server and pair with it, in one link.</summary>
internal static class PairingLinkOutput
{
	public static void WritePairingLink(this ConsoleOutput console, ServerAddress address, DeviceRole role, string code)
	{
		var fingerprint = address.Fingerprint is { } value ? $"&fp=sha256:{value}" : "";
		console.WriteLine($"Pair a new {role} device with this link. It works once and expires in {PairingCode.Lifetime.TotalMinutes} minutes.");
		console.WriteLine($"  fossegrim://{address.Host}:{address.Port}/pair?code={code}{fingerprint}");
	}
}
