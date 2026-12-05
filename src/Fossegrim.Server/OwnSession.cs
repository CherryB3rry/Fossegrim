using System.Runtime.InteropServices;

namespace Fossegrim.Server;

/// <summary>
/// The server that the app starts on Linux and macOS is a child of the app, in its session and with its terminal. It
/// leaves both, so that Ctrl+C in that terminal and closing it do not end the server along with the app: it gets a
/// session of its own, reads nothing, and writes what would go to the terminal nowhere. Its logs are in its data
/// directory. Windows starts it without a console, and under systemd it has a session and no terminal already.
/// </summary>
internal static partial class OwnSession
{
	private const int ReadWrite = 2;
	private const int StandardInput = 0;
	private const int StandardOutput = 1;
	private const int StandardError = 2;

	/// <summary>Before anything uses the console, which would keep the streams it found.</summary>
	public static void Enter()
	{
		if (OperatingSystem.IsWindows())
			return;
		// Fails for a process that leads its session already, as under systemd; that one has no terminal.
		_ = setsid();
		var nowhere = open("/dev/null", ReadWrite);
		if (nowhere < 0)
			return;
		_ = dup2(nowhere, StandardInput);
		foreach (var stream in (ReadOnlySpan<int>)[StandardOutput, StandardError])
			if (isatty(stream) == 1)
				_ = dup2(nowhere, stream);
		if (nowhere > StandardError)
			_ = close(nowhere);
	}

	[LibraryImport("libc")]
	private static partial int setsid();

	[LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
	private static partial int open(string path, int flags);

	[LibraryImport("libc")]
	private static partial int dup2(int from, int to);

	[LibraryImport("libc")]
	private static partial int isatty(int descriptor);

	[LibraryImport("libc")]
	private static partial int close(int descriptor);
}
