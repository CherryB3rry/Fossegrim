using System.Net;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Fossegrim.Server.Tests;

/// <summary>
/// Lets a test run the real web server with any listen address without opening a port to the network:
/// whatever it listens on becomes a free loopback port.
/// </summary>
internal sealed class LoopbackTransport : IConnectionListenerFactory
{
	private readonly SocketTransportFactory sockets = new(
		Options.Create(new SocketTransportOptions()), NullLoggerFactory.Instance);

	/// <summary>The addresses the server wanted to listen on.</summary>
	public List<EndPoint> Requested { get; } = [];

	public ValueTask<IConnectionListener> BindAsync(EndPoint endpoint, CancellationToken cancellationToken = default)
	{
		Requested.Add(endpoint);
		return sockets.BindAsync(new IPEndPoint(IPAddress.Loopback, 0), cancellationToken);
	}
}
