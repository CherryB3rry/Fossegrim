using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Fossegrim.Server.Networking;

/// <summary>The address in the network that leads to the internet, or else the name of the machine.</summary>
internal sealed class MachineAddress : IMachineAddress
{
	public string Find() =>
		NetworkInterface.GetAllNetworkInterfaces()
			.Where(network => network.OperationalStatus == OperationalStatus.Up
				&& network.NetworkInterfaceType != NetworkInterfaceType.Loopback)
			.Select(network => network.GetIPProperties())
			.Where(properties => properties.GatewayAddresses.Any(gateway => IsIPv4(gateway.Address)))
			.SelectMany(properties => properties.UnicastAddresses)
			.Select(unicast => unicast.Address)
			.FirstOrDefault(IsIPv4)?.ToString()
		?? Dns.GetHostName();

	private static bool IsIPv4(IPAddress address) => address.AddressFamily == AddressFamily.InterNetwork;
}
