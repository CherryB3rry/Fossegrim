using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using Microsoft.Extensions.Logging;

namespace TSLib.Testing;

using LogLevel = Microsoft.Extensions.Logging.LogLevel;

/// <param name="Everything">
/// Message, exception and every value the entry carries, including the public properties of objects and their bytes,
/// as a logger that writes structured data could show them.
/// </param>
public sealed record LogEntry(
	string Category,
	LogLevel Level,
	string Message,
	IReadOnlyDictionary<string, object?> ScopeProperties,
	string Everything);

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
			var everything = new StringBuilder();
			provider.scopes.ForEachScope((scope, props) =>
			{
				Describe(scope, everything);
				if (scope is IEnumerable<KeyValuePair<string, object?>> pairs)
					foreach (var (key, value) in pairs)
						props[key] = value;
			}, properties);
			var message = formatter(state, exception);
			everything.AppendLine(message).AppendLine(exception?.ToString());
			Describe(state, everything);
			provider.entries.Enqueue(new LogEntry(category, logLevel, message, properties, everything.ToString()));
		}
	}

	private static void Describe(object? value, StringBuilder into, int depth = 0)
	{
		switch (value)
		{
		case null:
			return;
		case string text:
			into.AppendLine(text);
			return;
		case byte[] bytes:
			into.AppendLine(Encoding.UTF8.GetString(bytes)).AppendLine(Convert.ToHexString(bytes));
			return;
		case IEnumerable<KeyValuePair<string, object?>> pairs:
			foreach (var (key, item) in pairs)
			{
				into.Append(key).Append('=');
				Describe(item, into, depth + 1);
			}
			return;
		case IEnumerable items when depth < 3:
			foreach (var item in items)
				Describe(item, into, depth + 1);
			return;
		}

		into.AppendLine(value.ToString());
		var type = value.GetType();
		if (depth >= 3 || type.IsPrimitive || type.IsEnum || value is Exception)
			return;
		foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
		{
			if (property.GetIndexParameters().Length > 0)
				continue;
			object? propertyValue;
			try
			{
				propertyValue = property.GetValue(value);
			}
			catch (Exception)
			{
				continue;
			}
			Describe(propertyValue, into, depth + 1);
		}
	}
}
