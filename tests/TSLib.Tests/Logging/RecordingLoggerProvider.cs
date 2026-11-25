using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace TSLib.Tests.Logging;

using LogLevel = Microsoft.Extensions.Logging.LogLevel;

public sealed record LogEntry(string Category, LogLevel Level, string Message, IReadOnlyDictionary<string, object?> ScopeProperties);

/// <summary>Logger provider that records every log entry, including the properties of the active scopes.</summary>
public sealed class RecordingLoggerProvider : ILoggerProvider, ISupportExternalScope
{
	private readonly ConcurrentQueue<LogEntry> entries = new();
	private IExternalScopeProvider scopes = new LoggerExternalScopeProvider();

	public IReadOnlyCollection<LogEntry> Entries => entries;

	public ILogger CreateLogger(string categoryName) => new RecordingLogger(this, categoryName);

	public void SetScopeProvider(IExternalScopeProvider scopeProvider) => scopes = scopeProvider;

	public void Dispose() { }

	private sealed class RecordingLogger(RecordingLoggerProvider provider, string category) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => provider.scopes.Push(state);

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			var properties = new Dictionary<string, object?>();
			provider.scopes.ForEachScope((scope, props) =>
			{
				if (scope is IEnumerable<KeyValuePair<string, object?>> pairs)
					foreach (var (key, value) in pairs)
						props[key] = value;
			}, properties);
			provider.entries.Enqueue(new LogEntry(category, logLevel, formatter(state, exception), properties));
		}
	}
}
