using System.ComponentModel;
using System.Diagnostics;
using Fossegrim.App.Texts;

namespace Fossegrim.App.Desktop;

/// <summary>
/// Starts the server program that comes with the app, in desktop mode and without a window. Nothing ties it to the
/// app: it keeps running when the app closes. On Linux and macOS it leaves the session and the terminal of the app by
/// itself, as soon as it starts.
/// </summary>
/// <param name="extraArguments">More arguments for the server, after the ones of desktop mode.</param>
/// <param name="adjust">Changes the start further, for example its environment.</param>
public sealed class ServerProcessLauncher(
	string program, IReadOnlyList<string>? extraArguments = null, Action<ProcessStartInfo>? adjust = null) : IServerLauncher
{
	private static string ProgramName => OperatingSystem.IsWindows() ? "fossegrim-server.exe" : "fossegrim-server";

	/// <summary>The server program in the folder <c>server</c> next to the app; <c>null</c> when the app has none with it.</summary>
	/// <param name="appDirectory">The folder of the app.</param>
	public static string? BundledProgram(string appDirectory)
	{
		var program = Path.Combine(appDirectory, "server", ProgramName);
		return File.Exists(program) ? program : null;
	}

	/// <summary>The command line that starts the server in desktop mode, also for the autostart.</summary>
	public static IReadOnlyList<string> CommandLine(string program, string dataDirectory) =>
		[program, "--desktop", "--data-dir", dataDirectory];

	public IStartedServer Start(string dataDirectory)
	{
		var commandLine = CommandLine(program, dataDirectory);
		var start = new ProcessStartInfo(commandLine[0])
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			WorkingDirectory = Path.GetDirectoryName(program)!,
		};
		foreach (var argument in commandLine.Skip(1).Concat(extraArguments ?? []))
			start.ArgumentList.Add(argument);
		adjust?.Invoke(start);
		try
		{
			return new StartedProcess(Process.Start(start)!);
		}
		catch (Win32Exception e)
		{
			throw new LocalServerException(string.Format(AppTexts.Culture, AppTexts.DesktopServerNotStarted, e.Message), e);
		}
	}

	/// <summary>A server program that was started.</summary>
	public sealed class StartedProcess : IStartedServer
	{
		public StartedProcess(Process process)
		{
			Process = process;
			Exited = ExitOf(process);
		}

		public Process Process { get; }

		public Task<int> Exited { get; }

		private static async Task<int> ExitOf(Process process)
		{
			await process.WaitForExitAsync();
			return process.ExitCode;
		}
	}
}
