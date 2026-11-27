namespace Fossegrim.App.Connection;

/// <summary>The one way connections to a server are made, so that every one of them checks the pinned certificate.</summary>
internal static class ServerTransport
{
	public static SocketsHttpHandler CreateHandler(ServerEndpoint server, CertificatePin pin)
	{
		var handler = new SocketsHttpHandler
		{
			// No proxy for a server on this machine, which another program could pose as.
			UseProxy = !ServerEndpoint.IsLoopback(server.Host),
			PooledConnectionLifetime = TimeSpan.FromMinutes(5),
		};
		handler.SslOptions.RemoteCertificateValidationCallback = pin.Callback;
		return handler;
	}
}
