using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Fossegrim.TeamSpeak.Tests;

/// <summary>Keeps every warning that is logged, of every category, for tests of what the log says.</summary>
internal sealed class RecordingLoggers : ILoggerFactory, ILogger
{
	private readonly ConcurrentQueue<string> warnings = new();

	public IReadOnlyList<string> Warnings => [.. warnings];

	public ILogger CreateLogger(string categoryName) => this;

	public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();

	public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
		Func<TState, Exception?, string> formatter)
	{
		if (logLevel == LogLevel.Warning)
			warnings.Enqueue(formatter(state, exception));
	}

	public void Dispose()
	{
	}
}
