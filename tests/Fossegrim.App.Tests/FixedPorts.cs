using System.Net;
using System.Net.Sockets;

namespace Fossegrim.App.Tests;

/// <summary>
/// Ports for servers that listen on a port that is known before they start, as the server on the machine of the user
/// does. They lie below the ports that the operating system hands out for port 0 and for outgoing connections, so no
/// server or client of a test running at the same time can take one. Each is handed out once per test run.
/// </summary>
internal static class FixedPorts
{
	/// <summary>Where the operating systems start to hand out ports by themselves, unless Linux says otherwise.</summary>
	private const int DefaultDynamicStart = 32768;

	private const int Count = 8000;

	private static readonly int End = DynamicStart();

	/// <summary>Another test run at the same time likely starts somewhere else.</summary>
	private static int next = End - Count + Random.Shared.Next(Count / 2);

	public static int Next()
	{
		while (true)
		{
			var port = Interlocked.Increment(ref next);
			if (port >= End)
				throw new InvalidOperationException("No fixed port is left for this test run.");
			if (IsFree(port))
				return port;
		}
	}

	private static bool IsFree(int port)
	{
		try
		{
			using var listener = new TcpListener(IPAddress.Loopback, port);
			listener.Start();
			return true;
		}
		catch (SocketException)
		{
			return false;
		}
	}

	private static int DynamicStart()
	{
		const string range = "/proc/sys/net/ipv4/ip_local_port_range";
		if (OperatingSystem.IsLinux() && File.Exists(range)
			&& int.TryParse(File.ReadAllText(range).Split((char[])['\t', ' '], StringSplitOptions.RemoveEmptyEntries)[0], out var start)
			&& start > Count + 1024)
			return Math.Min(start, DefaultDynamicStart);
		return DefaultDynamicStart;
	}
}
