using System.Net;
using Fossegrim.Core.Devices;
using Fossegrim.Server.Configuration;
using Fossegrim.Server.Storage;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Fossegrim.Server.Pairing;

/// <summary>Once the server is reachable: prints the pairing link for the first Owner, if there is none yet.</summary>
internal sealed class PairingAnnouncement(
	PairingService pairing,
	ServerOptions options,
	ListenAddressStore listenAddress,
	IServer server,
	ConsoleOutput console) : IHostedLifecycleService
{
	public Task StartedAsync(CancellationToken cancellationToken)
	{
		var address = ReachableAddress();
		listenAddress.Save(address);
		if (pairing.CreateFirstOwnerCode() is { } code)
			console.WritePairingLink(address, DeviceRole.Owner, code);
		return Task.CompletedTask;
	}

	// Port 0 means that the operating system has chosen a free port.
	private IPEndPoint ReachableAddress() =>
		options.Listen.Port == 0 && server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault() is { } url
			? IPEndPoint.Parse(new Uri(url).Authority)
			: options.Listen;

	public Task StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
