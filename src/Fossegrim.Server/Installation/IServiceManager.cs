using System.Net;

namespace Fossegrim.Server.Installation;

/// <summary>What the service runs.</summary>
internal sealed record ServiceDefinition(string ProgramFile, string DataDirectory, IPEndPoint? Listen, string? PublicAddress)
{
	/// <summary>The options of the server, as on its command line.</summary>
	public IReadOnlyList<string> Arguments =>
	[
		"--data-dir", DataDirectory,
		.. Listen is null ? Array.Empty<string>() : ["--listen", Listen.ToString()],
		.. PublicAddress is null ? Array.Empty<string>() : ["--public-address", PublicAddress],
	];
}

/// <summary>The service manager of one operating system.</summary>
internal interface IServiceManager
{
	string AdminRightsHint { get; }

	/// <summary>Where to look when the service does not start.</summary>
	string LogHint { get; }

	/// <summary>
	/// Installs or updates the service with autostart and starts it. Calls <paramref name="whileStopped"/> once no old
	/// service runs anymore.
	/// </summary>
	void Install(ServiceDefinition service, Action whileStopped);
}

internal static class OperatingSystemCommands
{
	/// <summary>Runs a command that has to succeed.</summary>
	public static void Require(this IOperatingSystem system, string program, params string[] arguments)
	{
		var result = system.Run(program, arguments);
		if (!result.Succeeded)
			throw new CommandException(
				$"{program} {string.Join(' ', arguments)} failed with exit code {result.ExitCode}: {result.Output}".TrimEnd(' ', ':'));
	}
}
