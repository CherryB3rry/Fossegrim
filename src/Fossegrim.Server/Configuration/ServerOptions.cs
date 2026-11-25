using System.Net;

namespace Fossegrim.Server.Configuration;

/// <summary>The settings the server needs before it starts. Everything else is in the database.</summary>
internal sealed record ServerOptions(string DataDirectory, IPEndPoint Listen)
{
	public const string DataDirectoryKey = "Fossegrim:DataDir";
	public const string ListenKey = "Fossegrim:Listen";

	private const int DefaultPort = 5443;

	public static ServerOptions Read(IConfiguration configuration)
	{
		var dataDirectory = configuration[DataDirectoryKey] is { Length: > 0 } configured
			? configured
			: DefaultDataDirectory.Current()
				?? throw new CommandException("No data directory found for the current user. Set one with --data-dir.");
		return new ServerOptions(Path.GetFullPath(dataDirectory), ReadListen(configuration[ListenKey]));
	}

	private static IPEndPoint ReadListen(string? configured)
	{
		if (string.IsNullOrEmpty(configured))
			return new IPEndPoint(IPAddress.Loopback, DefaultPort);

		var endPoint = IPAddress.TryParse(configured, out var address) ? new IPEndPoint(address, DefaultPort)
			: IPEndPoint.TryParse(configured, out var parsed) ? parsed
			: throw new CommandException($"'{configured}' is not an address to listen on. Example: 127.0.0.1:{DefaultPort}");
		if (!IPAddress.IsLoopback(endPoint.Address))
			throw new CommandException($"Cannot listen on {configured}: the server only listens on loopback addresses.");
		return endPoint;
	}
}
