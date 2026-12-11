using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Fossegrim.Core.Media;

namespace Fossegrim.Media.Processes;

/// <summary>Starts real processes, without a shell, with nothing to read on their input.</summary>
public sealed class ProcessRunner(TimeProvider time) : IProcessRunner
{
	public async Task<ProcessResult> RunAsync(ProcessRequest request, ProcessLimits limits, CancellationToken cancellationToken)
	{
		using var process = StartProcess(request);
		using var timeout = new CancellationTokenSource(limits.Timeout, time);
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
		// Reading ends once the process is killed, whether reading itself can be cancelled or not.
		using var killing = cancellation.Token.Register(() => Kill(process));
		var error = ReadAsync(process.StandardError.BaseStream, limits.MaxErrorBytes, failWhenFull: false);
		byte[] output;
		try
		{
			output = await ReadAsync(process.StandardOutput.BaseStream, limits.MaxOutputBytes, failWhenFull: true);
		}
		catch (OutputLimitExceededException)
		{
			Kill(process);
			await error;
			throw new MediaException(MediaProblem.ToolFailed, $"{NameOf(request)} wrote more than {limits.MaxOutputBytes} bytes.");
		}
		var errorText = await error;
		await process.WaitForExitAsync(CancellationToken.None);
		if (timeout.IsCancellationRequested)
			throw new MediaException(MediaProblem.ToolFailed, $"{NameOf(request)} did not answer within {limits.Timeout.TotalSeconds:0} seconds.");
		cancellationToken.ThrowIfCancellationRequested();
		return new ProcessResult(process.ExitCode, Encoding.UTF8.GetString(output), Encoding.UTF8.GetString(errorText));
	}

	public IRunningProcess Start(ProcessRequest request, int maxErrorBytes) => new RunningProcess(StartProcess(request), maxErrorBytes);

	private static Process StartProcess(ProcessRequest request)
	{
		var info = new ProcessStartInfo(request.FileName)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		foreach (var argument in request.Arguments)
			info.ArgumentList.Add(argument);
		var process = new Process { StartInfo = info };
		try
		{
			process.Start();
		}
		catch (Win32Exception e)
		{
			process.Dispose();
			throw new MediaException(MediaProblem.ToolFailed, $"{NameOf(request)} could not be started: {e.Message}");
		}
		process.StandardInput.Close();
		return process;
	}

	/// <summary>Reads to the end. Beyond the limit, it throws or drops the rest, so that the process never waits for a reader.</summary>
	private static async Task<byte[]> ReadAsync(Stream stream, int limit, bool failWhenFull)
	{
		var kept = new MemoryStream();
		var buffer = new byte[16 * 1024];
		try
		{
			int read;
			while ((read = await stream.ReadAsync(buffer)) > 0)
			{
				var room = limit - (int)kept.Length;
				if (read > room && failWhenFull)
					throw new OutputLimitExceededException();
				kept.Write(buffer, 0, Math.Min(read, room));
			}
		}
		catch (Exception e) when (e is IOException or ObjectDisposedException)
		{
			// The process was killed.
		}
		return kept.ToArray();
	}

	private static void Kill(Process process)
	{
		try
		{
			process.Kill(entireProcessTree: true);
		}
		catch (Exception e) when (e is InvalidOperationException or Win32Exception or NotSupportedException)
		{
			// It has ended already.
		}
	}

	private static string NameOf(ProcessRequest request) => Path.GetFileNameWithoutExtension(request.FileName);

	private sealed class OutputLimitExceededException : Exception;

	/// <summary>
	/// Disposing it only kills the program. The <see cref="Process"/> is disposed once its exit is seen: disposed while
	/// <see cref="Process.WaitForExitAsync"/> waits, it never reports the exit, and <see cref="Exited"/> would never complete.
	/// </summary>
	private sealed class RunningProcess : IRunningProcess
	{
		private readonly Process process;
		private readonly int maxErrorBytes;
		private readonly StringBuilder error = new();
		private readonly Lock gate = new();
		private readonly Lock life = new();
		private bool ended;

		public RunningProcess(Process process, int maxErrorBytes)
		{
			this.process = process;
			this.maxErrorBytes = maxErrorBytes;
			// Taken before the wait starts, which may dispose the process. The stream stays open after that.
			Output = process.StandardOutput.BaseStream;
			Exited = WaitAsync(ReadErrorAsync());
		}

		public Stream Output { get; }

		public Task<int> Exited { get; }

		public string Error
		{
			get
			{
				lock (gate)
					return error.ToString();
			}
		}

		public void Dispose()
		{
			lock (life)
			{
				if (!ended)
					Kill(process);
			}
		}

		/// <summary>Completes once the error output is read as well.</summary>
		private async Task<int> WaitAsync(Task errorRead)
		{
			try
			{
				await errorRead;
				await process.WaitForExitAsync();
				return process.ExitCode;
			}
			finally
			{
				lock (life)
				{
					ended = true;
					process.Dispose();
				}
			}
		}

		private async Task ReadErrorAsync()
		{
			var bytes = await ReadAsync(process.StandardError.BaseStream, maxErrorBytes, failWhenFull: false);
			lock (gate)
				error.Append(Encoding.UTF8.GetString(bytes));
		}
	}
}
