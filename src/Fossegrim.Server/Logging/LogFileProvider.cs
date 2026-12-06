using System.Globalization;
using System.Text;
using System.Threading.Channels;
using Fossegrim.Server.Storage;

namespace Fossegrim.Server.Logging;

/// <summary>
/// Writes the log to files in the data directory, beside the writer of the log, so that a slow disk does not hold up
/// the server. Entries that come faster than the disk takes them are dropped.
/// </summary>
internal sealed class LogFileProvider(DataDirectory directory, TimeProvider time) : ILoggerProvider
{
	private const long MaxFileSize = 10 * 1024 * 1024;
	private const int MaxFiles = 7;
	private const int QueueCapacity = 10_000;
	private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(5);

	private readonly Channel<string> queue = Channel.CreateBounded<string>(
		new BoundedChannelOptions(QueueCapacity) { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });
	private readonly TimeProvider clock = time;
	private Task writing = Task.CompletedTask;
	private volatile bool started;

	/// <summary>
	/// Entries before the start are not written: commands that run next to a running server must not write into its files.
	/// </summary>
	public void Start()
	{
		if (started)
			return;
		started = true;
		writing = Task.Run(WriteAsync);
	}

	public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

	/// <summary>
	/// Completes once the log file is closed: after <see cref="Dispose"/> has written what was left, or when writing failed.
	/// Before the start there is no file, and it is complete.
	/// </summary>
	public Task Closed => writing;

	/// <summary>Waits a moment for the entries that are not written yet.</summary>
	public void Dispose()
	{
		queue.Writer.TryComplete();
		writing.Wait(DisposeTimeout);
	}

	private async Task WriteAsync()
	{
		using var file = new RotatingLogFile(directory.LogsDirectory, MaxFileSize, MaxFiles);
		while (await queue.Reader.WaitToReadAsync())
		{
			while (queue.Reader.TryRead(out var entry))
				file.Write(entry);
			file.Flush();
		}
	}

	private sealed class FileLogger(LogFileProvider provider, string category) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => provider.started && logLevel != LogLevel.None;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (!IsEnabled(logLevel))
				return;
			var message = formatter(state, exception);
			if (exception is not null)
				message = $"{message}\n{exception}";
			var timestamp = provider.clock.GetUtcNow().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
			provider.queue.Writer.TryWrite($"{timestamp} {Abbreviation(logLevel),-5} {category}: {Lines(message)}\n");
		}

		private static string Abbreviation(LogLevel level) => level switch
		{
			LogLevel.Trace => "trce",
			LogLevel.Debug => "dbug",
			LogLevel.Information => "info",
			LogLevel.Warning => "warn",
			LogLevel.Error => "fail",
			_ => "crit",
		};

		/// <summary>
		/// Indents every further line, so that no text in a message can look like an entry of its own, and replaces
		/// control characters, which could change what a terminal shows.
		/// </summary>
		private static string Lines(string message)
		{
			var text = new StringBuilder(message.Length);
			var lines = message.ReplaceLineEndings("\n").Split('\n');
			for (var i = 0; i < lines.Length; i++)
			{
				if (i > 0)
					text.Append("\n    ");
				foreach (var c in lines[i])
					text.Append(char.IsControl(c) && c != '\t' ? '�' : c);
			}
			return text.ToString();
		}
	}
}
