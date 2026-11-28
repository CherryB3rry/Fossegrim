using System.Net;
using System.Net.Sockets;
using Fossegrim.App.Desktop;

namespace Fossegrim.App.Tests;

/// <summary>
/// Starts the server that the app runs on this machine, in this process instead of its own. Each one keeps running
/// when the app closes, until it is told to stop or the test ends.
/// </summary>
/// <param name="port">Where the servers listen.</param>
internal sealed class InProcessServers(int port) : IServerLauncher, IAsyncDisposable
{
	private readonly List<Task<RunningServer>> started = [];

	/// <summary>How often a server was started.</summary>
	public int Starts
	{
		get
		{
			lock (started)
				return started.Count;
		}
	}

	/// <summary>The server started last.</summary>
	public Task<RunningServer> Last
	{
		get
		{
			lock (started)
				return started[^1];
		}
	}

	/// <summary>Returns once the server listens, as a program that the app has to wait for would some time later.</summary>
	public IStartedServer Start(string dataDirectory)
	{
		// Not on the thread of the app that called, which waits for it.
		var server = Task.Run(() => RunningServer.Start(dataDirectory, networkAccess: false, desktop: true, port: port));
		lock (started)
			started.Add(server);
		((IAsyncResult)server).AsyncWaitHandle.WaitOne();
		return new Started(server);
	}

	/// <summary>A port of the machine that nothing listens on.</summary>
	public static int FreePort()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}

	public async ValueTask DisposeAsync()
	{
		List<Task<RunningServer>> all;
		lock (started)
			all = [.. started];
		foreach (var server in all)
		{
			try
			{
				await (await server).DisposeAsync();
			}
			catch (Exception) when (server.IsFaulted)
			{
			}
		}
	}

	private sealed class Started(Task<RunningServer> server) : IStartedServer
	{
		public Task<int> Exited { get; } = ExitOf(server);

		private static async Task<int> ExitOf(Task<RunningServer> server)
		{
			try
			{
				await (await server).Stopped;
				return 0;
			}
			catch (Exception)
			{
				return 1;
			}
		}
	}
}
