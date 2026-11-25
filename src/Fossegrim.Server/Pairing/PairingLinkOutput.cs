using System.Net;
using Fossegrim.Core.Devices;

namespace Fossegrim.Server.Pairing;

/// <summary>Everything the app needs to reach this server and pair with it, in one link.</summary>
internal static class PairingLinkOutput
{
	public static void WritePairingLink(this ConsoleOutput console, IPEndPoint address, DeviceRole role, string code)
	{
		console.WriteLine($"Pair a new {role} device with this link. It works once and expires in {PairingCode.Lifetime.TotalMinutes} minutes.");
		console.WriteLine($"  fossegrim://{address}/pair?code={code}");
	}
}
