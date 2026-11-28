namespace Fossegrim.App.Desktop;

/// <summary>What the app needs to run the server on this machine, for its own user.</summary>
/// <param name="DataDirectory">Where that server keeps its data, and writes the pairing link for the app.</param>
/// <param name="Port">Where that server listens on loopback.</param>
public sealed record DesktopEnvironment(string DataDirectory, int Port, IServerLauncher Launcher, IAutostart Autostart);

/// <summary>Starts the server in the background, so that it keeps running when the app closes.</summary>
public interface IServerLauncher
{
	/// <exception cref="LocalServerException">It could not be started.</exception>
	IStartedServer Start(string dataDirectory);
}

/// <summary>A server the app has started.</summary>
public interface IStartedServer
{
	/// <summary>Completes with the exit code once it has ended.</summary>
	Task<int> Exited { get; }
}

/// <summary>The server on this machine could not be started or reached.</summary>
public sealed class LocalServerException(string message, Exception? inner = null) : Exception(message, inner);
