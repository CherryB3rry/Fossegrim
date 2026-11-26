using System.Runtime.InteropServices;
using Fossegrim.Core.Devices;
using Fossegrim.Server.Configuration;
using Fossegrim.Server.Networking;
using Fossegrim.Server.Pairing;
using Fossegrim.Server.Storage;
using Microsoft.Data.Sqlite;

namespace Fossegrim.Server.Installation;

/// <summary>
/// install-service: the server as a service that starts with the system and runs as a user without admin rights.
/// Running it again updates the service and keeps the data.
/// </summary>
internal sealed class ServiceInstaller(
	IOperatingSystem system,
	ServerOptions options,
	DataDirectory directory,
	Database database,
	ServerAddressStore serverAddress,
	PairingService pairing,
	ConsoleOutput console,
	TimeProvider time)
{
	public static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(2);
	public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

	public async Task Install()
	{
		var manager = ManagerFor(system.Platform)
			?? throw new CommandException("install-service supports Linux with systemd and Windows.");
		if (!system.HasAdminRights)
			throw new CommandException(manager.AdminRightsHint);
		var program = system.ProgramFile
			?? throw new CommandException("install-service needs the release build of fossegrim-server, which is a single file.");

		var service = new ServiceDefinition(system.InstalledProgramFile, options.DataDirectory, options.Listen, options.PublicAddress);
		manager.Install(service, whileStopped: () =>
		{
			if (!IsSameFile(program, service.ProgramFile))
				system.CopyProgram(program, service.ProgramFile);
			if (File.Exists(directory.DatabaseFile))
				serverAddress.Forget();
		});

		var address = await WaitUntilReachable(manager);
		console.WriteLine("Fossegrim runs as a service now and starts with the system.");
		var firstOwnerCode = pairing.CreateFirstOwnerCode();
		console.WritePairingLink(address,
			firstOwnerCode is null ? DeviceRole.Operator : DeviceRole.Owner,
			firstOwnerCode ?? pairing.CreateCode(DeviceRole.Operator));
		if (address.Fingerprint is not null)
			console.WriteLine($"Other machines connect to TCP port {address.Port}. The firewall has to allow it.");
	}

	private IServiceManager? ManagerFor(OSPlatform platform) =>
		platform == OSPlatform.Linux ? new SystemdServiceManager(system)
		: platform == OSPlatform.Windows ? new WindowsServiceManager(system)
		: null;

	private bool IsSameFile(string first, string second) => string.Equals(first, second,
		system.Platform == OSPlatform.Windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

	/// <summary>The service saves where it is reachable once it has started.</summary>
	private async Task<ServerAddress> WaitUntilReachable(IServiceManager manager)
	{
		var deadline = time.GetUtcNow() + StartTimeout;
		while (true)
		{
			if (SavedAddress() is { } address)
				return address;
			if (time.GetUtcNow() >= deadline)
				throw new CommandException($"The service has not started within {StartTimeout.TotalMinutes} minutes. {manager.LogHint}");
			await Task.Delay(PollInterval, time);
		}
	}

	private ServerAddress? SavedAddress()
	{
		if (!File.Exists(directory.DatabaseFile))
			return null;
		try
		{
			// The service may still be updating the database.
			database.RequireCurrentVersion();
			return serverAddress.Load();
		}
		catch (Exception e) when (e is SqliteException or CommandException)
		{
			return null;
		}
	}
}
