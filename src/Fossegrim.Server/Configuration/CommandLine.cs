using System.Diagnostics.CodeAnalysis;
using Fossegrim.Core.Devices;

namespace Fossegrim.Server.Configuration;

internal enum ServerCommand
{
	Run,
	Pair,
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

		Options:
		  --data-dir <path>       Directory for everything the server keeps
		  --listen <address:port> Address to listen on (default 127.0.0.1:5443). Any address but loopback, for
		                          example 0.0.0.0:5443, makes the server reachable from the network with HTTPS
		  --public-address <host> Domain or IP address for pairing links, if other machines reach the server
		                          under another address than its own
		  --help                  Show this text

		Settings of .NET's configuration can be given as --Section:Key=value.
		""";

	public static bool TryParse(string[] args, [NotNullWhen(true)] out CommandLine? result, [NotNullWhen(false)] out string? error)
	{
		var isPair = args is ["pair", ..];
		var pairRole = DeviceRole.Operator;
		var isHelp = false;
		var configuration = new List<string>();
		result = null;

		var remaining = new Queue<string>(isPair ? args[1..] : args);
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

		var command = isHelp ? ServerCommand.Help : isPair ? ServerCommand.Pair : ServerCommand.Run;
		result = new CommandLine(command, pairRole, [.. configuration]);
		error = null;
		return true;
	}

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
