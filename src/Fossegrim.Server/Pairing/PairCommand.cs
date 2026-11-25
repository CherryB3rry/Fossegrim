using Fossegrim.Core.Devices;
using Fossegrim.Server.Configuration;
using Fossegrim.Server.Storage;

namespace Fossegrim.Server.Pairing;

/// <summary>
/// Prints a new pairing link from the command line, next to a running server or while it is stopped.
/// Whoever can run it can already read the server's data, so it needs no token.
/// </summary>
internal sealed class PairCommand(
	DataDirectory directory,
	Database database,
	PairingService pairing,
	ServerOptions options,
	ServerAddressStore serverAddress,
	ConsoleOutput console)
{
	public void Run(DeviceRole role)
	{
		// Creating a database here would print a code that no running server knows.
		if (!File.Exists(directory.DatabaseFile))
			throw new CommandException(
				$"There is no server data in {directory.Path}. Start the server first, or set its directory with --data-dir.");
		database.RequireCurrentVersion();
		var address = serverAddress.Load()
			?? throw new CommandException("The server has not been running yet. Start the server first.");
		console.WritePairingLink(address.WithPublicAddress(options.PublicAddress), role, pairing.CreateCode(role));
	}
}
