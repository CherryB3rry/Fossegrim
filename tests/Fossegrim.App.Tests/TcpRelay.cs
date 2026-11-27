using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace Fossegrim.App.Tests;

/// <summary>
/// The network between app and server: passes every connection on to a port of this machine, until the test cuts it.
/// The test can also put another server behind the same address.
/// </summary>
internal sealed class TcpRelay : IAsyncDisposable
{
	private readonly TcpListener listener = new(IPAddress.Loopback, 0);
	private readonly ConcurrentDictionary<TcpClient, TcpClient> open = new();
	private readonly CancellationTokenSource stop = new();
	private readonly Task accepting;
	private volatile bool cut;

	public TcpRelay(int target)
	{
		Target = target;
		listener.Start();
		accepting = Accept();
	}

	public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

	/// <summary>Where new connections go.</summary>
	public int Target { get; set; }

	/// <summary>Breaks every open connection and refuses new ones until <see cref="Restore"/>.</summary>
	public void Cut()
	{
		cut = true;
		CloseAll();
	}

	public void Restore() => cut = false;

	/// <summary>Breaks every open connection; new ones work.</summary>
	public void Drop() => CloseAll();

	public async ValueTask DisposeAsync()
	{
		await stop.CancelAsync();
		listener.Stop();
		CloseAll();
		await accepting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		stop.Dispose();
	}

	private void CloseAll()
	{
		foreach (var (client, server) in open)
		{
			client.Dispose();
			server.Dispose();
			open.TryRemove(client, out _);
		}
	}

	private async Task Accept()
	{
		while (!stop.IsCancellationRequested)
		{
			var client = await listener.AcceptTcpClientAsync(stop.Token);
			if (cut)
			{
				client.Client.LingerState = new LingerOption(true, 0);
				client.Dispose();
				continue;
			}
			_ = Relay(client);
		}
	}

	private async Task Relay(TcpClient client)
	{
		var server = new TcpClient();
		try
		{
			await server.ConnectAsync(IPAddress.Loopback, Target, stop.Token);
			open[client] = server;
			var up = client.GetStream().CopyToAsync(server.GetStream(), stop.Token);
			var down = server.GetStream().CopyToAsync(client.GetStream(), stop.Token);
			await Task.WhenAny(up, down);
		}
		catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
		{
		}
		finally
		{
			open.TryRemove(client, out _);
			client.Dispose();
			server.Dispose();
		}
	}
}
