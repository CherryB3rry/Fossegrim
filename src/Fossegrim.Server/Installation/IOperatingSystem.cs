using System.Runtime.InteropServices;

namespace Fossegrim.Server.Installation;

/// <summary>What a command printed and how it ended.</summary>
internal sealed record CommandResult(int ExitCode, string Output)
{
	public bool Succeeded => ExitCode == 0;
}

/// <summary>
/// Everything the server asks of the operating system to check its own rights and to install itself as a service:
/// running system commands, writing system files and installing the program.
/// </summary>
internal interface IOperatingSystem
{
	OSPlatform Platform { get; }

	/// <summary>Whether this process runs as root or as an administrator with full rights.</summary>
	bool HasAdminRights { get; }

	/// <summary>The executable of this program, or <c>null</c> when it does not consist of one file.</summary>
	string? ProgramFile { get; }

	/// <summary>Where install-service puts the program.</summary>
	string InstalledProgramFile { get; }

	/// <summary>
	/// Runs a command and waits for its end. Its output contains standard output and standard error. A command that runs
	/// too long or prints too much is killed.
	/// </summary>
	/// <exception cref="CommandException">The command does not exist, ran too long or printed too much.</exception>
	CommandResult Run(string program, params string[] arguments);

	/// <summary>Writes a file that everybody may read and only an administrator may change.</summary>
	void WriteFile(string path, string content);

	/// <summary>Replaces the installed program with this one, even while the old one runs.</summary>
	void CopyProgram(string from, string to);
}
