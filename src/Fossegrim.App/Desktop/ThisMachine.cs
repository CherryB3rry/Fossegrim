using Fossegrim.App.Connection;

namespace Fossegrim.App.Desktop;

/// <summary>Desktop mode on this machine, with the server program that comes with the app.</summary>
internal static class ThisMachine
{
	/// <returns><c>null</c> when the app has no server with it.</returns>
	public static DesktopEnvironment? Desktop()
	{
		if (ServerProcessLauncher.BundledProgram(AppContext.BaseDirectory) is not { } program)
			return null;
		var dataDirectory = LocalServerDirectory.OfThisUser();
		return new DesktopEnvironment(
			dataDirectory,
			ServerEndpoint.DefaultPort,
			new ServerProcessLauncher(program),
			Autostart.ForThisMachine(ServerProcessLauncher.CommandLine(program, dataDirectory),
				Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "fossegrim")));
	}

	/// <summary>
	/// What the app does when the autostart runs it: starts the server unless it runs, and ends without a window.
	/// </summary>
	/// <returns>The exit code of the app.</returns>
	public static int StartServer()
	{
		if (Desktop() is not { } desktop)
			return 1;
		try
		{
			new LocalServer(desktop, TimeProvider.System).EnsureRunning(CancellationToken.None).GetAwaiter().GetResult();
			return 0;
		}
		catch (LocalServerException)
		{
			return 1;
		}
	}
}
