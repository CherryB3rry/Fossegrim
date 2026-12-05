using System.Diagnostics.CodeAnalysis;
using Fossegrim.Core.Devices;

namespace Fossegrim.Server.Configuration;

internal enum ServerCommand
{
	Run,
	Pair,
	InstallService,
	Help,
}

/// <summary>
/// The command line in Fossegrim's own form, translated for .NET's configuration.
/// Unknown arguments are refused, because .NET's configuration would silently ignore them.
/// </summary>
internal sealed record CommandLine(ServerCommand Command, DeviceRole PairRole, string[] ConfigurationArguments)
{
	public const string Usage = """
		Usage:
		  fossegrim-server [options]                 Start the server
		  fossegrim-server pair [--owner] [options]  Print a pairing link for a new Operator (or Owner) device
		  fossegrim-server install-service [options] Install the server as a service that starts with the system,
		                                             start it and print a pairing link. Needs admin rights once

		Options:
		  --data-dir <path>       Directory for everything the server keeps
		  --listen <address:port> Address to listen on (default 127.0.0.1:5443). Any address but loopback, for
		                          example 0.0.0.0:5443, makes the server reachable from the network with HTTPS
		  --public-address <host> Domain or IP address for pairing links, if other machines reach the server
		                          under another address than its own
		  --desktop               Started by the app on the machine of its user: write a new Owner pairing link
		                          into a file of the data directory on every start
		  --help                  Show this text

		Other machines reach the server on the TCP port of --listen (5443 unless set otherwise).
		The firewall has to allow it.

		Settings of .NET's configuration can be given as --Section:Key=value.
		""";

	public static bool TryParse(string[] args, [NotNullWhen(true)] out CommandLine? result, [NotNullWhen(false)] out string? error)
	{
		var isPair = args is ["pair", ..];
		var isInstall = args is ["install-service", ..];
		var pairRole = DeviceRole.Operator;
		var isHelp = false;
		var configuration = new List<string>();
		result = null;

		var remaining = new Queue<string>(isPair || isInstall ? args[1..] : args);
		while (remaining.TryDequeue(out var argument))
		{
			var (name, value) = argument.Split('=', 2) is [var left, var right] ? (left, right) : (argument, null);
			if (argument is "--help" or "-h")
			{
				isHelp = true;
			}
			else if (argument == "--owner" && isPair)
			{
				pairRole = DeviceRole.Owner;
			}
			else if (argument == "--desktop" && !isPair && !isInstall)
			{
				configuration.Add($"--{ServerOptions.DesktopKey}=true");
			}
			else if (ConfigurationKey(name) is { } key)
			{
				if (value is null && remaining.TryPeek(out var next) && !next.StartsWith('-'))
					value = remaining.Dequeue();
				if (string.IsNullOrWhiteSpace(value))
				{
					error = $"{name} needs a value.";
					return false;
				}
				configuration.Add($"--{key}={value}");
			}
			else if (value is not null && IsDotNetSetting(name))
			{
				configuration.Add(argument);
			}
			else
			{
				error = $"Unknown argument: {argument}";
				return false;
			}
		}

		if (isInstall && !configuration.Any(setting => setting.StartsWith($"--{ServerOptions.DataDirectoryKey}=", StringComparison.Ordinal))
			&& DefaultDataDirectory.ForService() is { } serviceDirectory)
			configuration.Add($"--{ServerOptions.DataDirectoryKey}={serviceDirectory}");

		var command = isHelp ? ServerCommand.Help
			: isPair ? ServerCommand.Pair
			: isInstall ? ServerCommand.InstallService
			: ServerCommand.Run;
		result = new CommandLine(command, pairRole, [.. configuration]);
		error = null;
		return true;
	}

	/// <summary>Whether the server runs in desktop mode, started by the app on the machine of its user.</summary>
	public bool IsDesktop => ConfigurationArguments.Contains($"--{ServerOptions.DesktopKey}=true");

	/// <summary>
	/// A setting in a section of .NET's configuration, for example <c>--Logging:Console:FormatterName=systemd</c>,
	/// or one that the in-memory host of the tests passes to the program.
	/// </summary>
	private static bool IsDotNetSetting(string name) =>
		name.StartsWith("--", StringComparison.Ordinal)
		&& (name.Contains(':') || name is "--Fossegrim" or "--environment" or "--contentRoot" or "--applicationName");

	private static string? ConfigurationKey(string option) => option switch
	{
		"--data-dir" => ServerOptions.DataDirectoryKey,
		"--listen" => ServerOptions.ListenKey,
		"--public-address" => ServerOptions.PublicAddressKey,
		_ => null,
	};
}
