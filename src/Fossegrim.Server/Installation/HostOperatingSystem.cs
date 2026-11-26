using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Fossegrim.Server.Installation;

/// <summary>The operating system this process runs on.</summary>
internal sealed class HostOperatingSystem : IOperatingSystem
{
	private const UnixFileMode Readable = UnixFileMode.UserRead | UnixFileMode.UserWrite
		| UnixFileMode.GroupRead | UnixFileMode.OtherRead;

	private const UnixFileMode Executable = Readable
		| UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

	public OSPlatform Platform { get; } =
		OperatingSystem.IsWindows() ? OSPlatform.Windows : OperatingSystem.IsMacOS() ? OSPlatform.OSX : OSPlatform.Linux;

	public bool HasAdminRights => Environment.IsPrivilegedProcess;

	// A program of one file has no location for its assemblies.
	public string? ProgramFile =>
		string.IsNullOrEmpty(typeof(HostOperatingSystem).Assembly.Location) ? Environment.ProcessPath : null;

	public string InstalledProgramFile { get; } = OperatingSystem.IsWindows()
		? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Fossegrim", "fossegrim-server.exe")
		: "/opt/fossegrim/fossegrim-server";

	public CommandResult Run(string program, params string[] arguments)
	{
		var start = new ProcessStartInfo(program)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
		};
		foreach (var argument in arguments)
			start.ArgumentList.Add(argument);

		Process process;
		try
		{
			process = Process.Start(start)!;
		}
		catch (Win32Exception)
		{
			throw new CommandException($"The command {program} was not found.");
		}
		using (process)
		{
			var error = process.StandardError.ReadToEndAsync();
			var output = process.StandardOutput.ReadToEnd();
			process.WaitForExit();
			return new CommandResult(process.ExitCode, (output + error.Result).Trim());
		}
	}

	public void WriteFile(string path, string content)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, content);
		if (!OperatingSystem.IsWindows())
			File.SetUnixFileMode(path, Readable);
	}

	public void CopyProgram(string from, string to)
	{
		var directory = Path.GetDirectoryName(to)!;
		if (OperatingSystem.IsWindows())
		{
			Directory.CreateDirectory(directory);
			File.Copy(from, to, overwrite: true);
			return;
		}

		Directory.CreateDirectory(directory, Executable);
		// A new file under the old name, so that a running program keeps its file.
		var temporary = Path.Combine(directory, $".{Path.GetFileName(to)}.new");
		File.Copy(from, temporary, overwrite: true);
		File.SetUnixFileMode(temporary, Executable);
		File.Move(temporary, to, overwrite: true);
	}
}
