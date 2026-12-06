using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Fossegrim.Server.Tests;

/// <summary>The server program in a process of its own, with all it writes to the console.</summary>
internal sealed class ProgramRun : IDisposable
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

	/// <summary>The discard port of the machine itself, where nothing listens.</summary>
	private const string Unreachable = "http://127.0.0.1:9";

	private readonly Process process;
	private readonly StringBuilder output = new();
	private readonly StringBuilder error = new();

	private ProgramRun(Process process)
	{
		this.process = process;
		process.OutputDataReceived += (_, e) => Append(output, e.Data);
		process.ErrorDataReceived += (_, e) => Append(error, e.Data);
		process.BeginOutputReadLine();
		process.BeginErrorReadLine();
	}

	public static ProgramRun Start(string[] args)
	{
		// The program inherits the rights of the test run, and refuses to run with admin rights, as CI on Windows has.
		Assert.SkipWhen(Environment.IsPrivilegedProcess, "The server does not run with admin rights.");
		var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		// The server asks GitHub for yt-dlp on its start. Through a proxy that cannot be reached, nothing leaves the machine.
		foreach (var proxy in new[] { "HTTPS_PROXY", "HTTP_PROXY", "ALL_PROXY", "https_proxy", "http_proxy", "all_proxy" })
			start.Environment[proxy] = Unreachable;
		start.Environment.Remove("NO_PROXY");
		start.Environment.Remove("no_proxy");
		start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "fossegrim-server.dll"));
		foreach (var arg in args)
			start.ArgumentList.Add(arg);
		return new ProgramRun(Process.Start(start)!);
	}

	/// <summary>Waits until the program has written a line that matches.</summary>
	public async Task<Match> WaitFor(string pattern, CancellationToken cancellationToken)
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		patience.CancelAfter(Patience);
		while (true)
		{
			var match = Regex.Match(Read(output), pattern);
			if (match.Success)
				return match;
			Assert.False(process.HasExited, $"The program has stopped: {Read(error)}");
			await Task.Delay(20, patience.Token);
		}
	}

	/// <summary>Waits until the program has ended by itself and returns its exit code.</summary>
	public async Task<int> Exited(CancellationToken cancellationToken)
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		patience.CancelAfter(Patience);
		await process.WaitForExitAsync(patience.Token);
		return process.ExitCode;
	}

	/// <summary>Ends the program and returns what it wrote to standard output and standard error.</summary>
	public (string Output, string Error) Stop()
	{
		if (!process.HasExited)
			process.Kill(entireProcessTree: true);
		process.WaitForExit();
		return (Read(output), Read(error));
	}

	public void Dispose()
	{
		Stop();
		process.Dispose();
	}

	private static void Append(StringBuilder into, string? line)
	{
		if (line is null)
			return;
		lock (into)
			into.AppendLine(line);
	}

	private static string Read(StringBuilder from)
	{
		lock (from)
			return from.ToString();
	}
}
