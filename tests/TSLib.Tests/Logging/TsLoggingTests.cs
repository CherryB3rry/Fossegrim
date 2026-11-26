using Microsoft.Extensions.Logging;
using TSLib.Helper;
using TSLib.Messages;
using TSLib.Scheduler;
using TSLib.Testing;

namespace TSLib.Tests.Logging;

using LogLevel = Microsoft.Extensions.Logging.LogLevel;

// TsLogging.LoggerFactory is process-wide. Tests in one collection run one after another,
// so keep every test that installs a factory in this collection.
[Collection(nameof(TsLogging))]
public sealed class TsLoggingTests : IDisposable
{
	private readonly RecordingLoggerProvider recorder = new();
	private readonly ILoggerFactory factory;

	public TsLoggingTests()
	{
		factory = LoggerFactory.Create(builder => builder
			.SetMinimumLevel(LogLevel.Trace)
			.AddProvider(recorder));
		TsLogging.LoggerFactory = factory;
	}

	public void Dispose()
	{
		TsLogging.LoggerFactory = null;
		factory.Dispose();
	}

	[Fact]
	public void UnknownNotificationIsLoggedToTheConfiguredFactory()
	{
		var processor = new AsyncMessageProcessor(_ => NotificationType.Unknown);

		processor.PushMessage("notifymystery foo=bar"u8.ToArray());

		Assert.Contains(recorder.Entries, e =>
			e.Category == "TSLib.BaseMessageProcessor"
			&& e.Level == LogLevel.Debug
			&& e.Message == "Maybe unknown notification: notifymystery");
	}

	[Fact]
	public async Task LogsOnABotsSchedulerThreadCarryItsBotId()
	{
		using var scheduler = new DedicatedTaskScheduler(new Id(7));
		var processor = new AsyncMessageProcessor(_ => NotificationType.Unknown);
		var fired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		// Timers run on the bot's own thread, like the bot's real work.
		await scheduler.Invoke(() => scheduler.CreateTimer(() =>
		{
			processor.PushMessage("notifyonthread"u8.ToArray());
			fired.TrySetResult();
		}, TimeSpan.FromMilliseconds(1), active: true));
		await fired.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		var entry = recorder.Entries.First(e => e.Message == "Maybe unknown notification: notifyonthread");
		Assert.Equal("7", entry.ScopeProperties.GetValueOrDefault("BotId"));
	}
}
