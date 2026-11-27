using System.Net;
using Fossegrim.Core.Devices;
using Fossegrim.Server.Configuration;
using Fossegrim.Server.Networking;
using Fossegrim.Server.Storage;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Fossegrim.Server.Pairing;

/// <summary>
/// Once the server is reachable: prints the pairing link for the first Owner, if there is none yet. In desktop mode it
/// also writes a link for a new Owner into a file for the app, on every start, so that a reinstalled app can pair too.
/// </summary>
internal sealed class PairingAnnouncement(
	PairingService pairing,
	ServerOptions options,
	DataDirectory directory,
	ListenAddress listenAddress,
	ServerAddressStore serverAddress,
	ServerCertificate certificate,
	IMachineAddress machineAddress,
	IServer server,
	ConsoleOutput console) : IHostedLifecycleService
{
	public Task StartedAsync(CancellationToken cancellationToken)
	{
		var address = ReachableAddress();
		serverAddress.Save(address);
		var firstOwnerCode = pairing.CreateFirstOwnerCode();
		if (firstOwnerCode is not null)
			console.WritePairingLink(address, DeviceRole.Owner, firstOwnerCode);
		if (options.Desktop)
			DataDirectory.WritePrivateFile(directory.OwnerLinkFile, PairingLinkOutput.PairingLink(
				OnThisMachine(address), firstOwnerCode ?? pairing.CreateCode(DeviceRole.Owner)));
		return Task.CompletedTask;
	}

	/// <summary>The app runs on the same machine, which reaches the server on loopback whatever it listens on.</summary>
	private ServerAddress OnThisMachine(ServerAddress reachable)
	{
		var listen = listenAddress.EndPoint.Address;
		var host = listen.Equals(IPAddress.Any) ? UrlHost.Of(IPAddress.Loopback)
			: listen.Equals(IPAddress.IPv6Any) ? UrlHost.Of(IPAddress.IPv6Loopback)
			: UrlHost.Of(listen);
		return reachable with { Host = host };
	}

	private ServerAddress ReachableAddress()
	{
		var listen = listenAddress.EndPoint;
		// Port 0 means that the operating system has chosen a free port.
		var port = listen.Port == 0 && server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault() is { } url
			? new Uri(url).Port
			: listen.Port;
		if (!listenAddress.IsNetworkAccess)
			return new ServerAddress(UrlHost.Of(listen.Address), port, Fingerprint: null);

		var host = options.PublicAddress
			?? (listen.Address.Equals(IPAddress.Any) || listen.Address.Equals(IPAddress.IPv6Any)
				? machineAddress.Find()
				: UrlHost.Of(listen.Address));
		return new ServerAddress(host, port, certificate.Fingerprint);
	}

	public Task StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
