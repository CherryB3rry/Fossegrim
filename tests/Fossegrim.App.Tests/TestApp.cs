using Fossegrim.App.Bots;
using Fossegrim.App.Pairing;

namespace Fossegrim.App.Tests;

/// <summary>
/// The app as its user sees it, without drawing it: the view models of its pages. Everything they change is done on
/// one thread of their own, as on the UI thread of the real app.
/// </summary>
internal sealed class TestApp : IAsyncDisposable
{
	/// <summary>Only so that an app that never shows what a test expects does not hang the test run.</summary>
	private static readonly TimeSpan HangGuard = TimeSpan.FromMinutes(2);

	private readonly SerialUiThread ui;

	private TestApp(SerialUiThread ui, MainViewModel main)
	{
		this.ui = ui;
		Main = main;
	}

	public MainViewModel Main { get; }

	public PairingViewModel Pairing => Assert.IsType<PairingViewModel>(Read(() => Main.Page));

	public BotListViewModel BotList => Assert.IsType<BotListViewModel>(Read(() => Main.Page));

	public Desktop.DesktopViewModel Desktop => Assert.IsType<Desktop.DesktopViewModel>(Read(() => Main.Desktop));

	/// <param name="directory">Where the app keeps its files; the same directory for the app started again.</param>
	/// <param name="time">The clock of the app, which only the test moves.</param>
	/// <param name="desktop">How the app runs the server on this machine; <c>null</c> for an app without it.</param>
	/// <param name="systemLanguage">The language the system is set to; <c>null</c> for the one of the test run.</param>
	public static async Task<TestApp> Start(string directory, MemoryKeyStore keyStore, TimeProvider time,
		bool privateFileFallback = true, Desktop.DesktopEnvironment? desktop = null,
		System.Globalization.CultureInfo? systemLanguage = null)
	{
		var ui = new SerialUiThread();
		var environment = new AppEnvironment(directory, keyStore, privateFileFallback, ui, "Test PC",
			// Again at once, so that no test has to move the clock for the app to connect again.
			_ => TimeSpan.Zero)
		{
			Time = time,
			Desktop = desktop,
			SystemLanguage = systemLanguage,
		};
		var main = await ui.Run(() => new MainViewModel(environment));
		await ui.Run(main.StartAsync);
		return new TestApp(ui, main);
	}

	/// <summary>Reads what the app shows, on its thread.</summary>
	public T Read<T>(Func<T> read) => ui.Run(read).GetAwaiter().GetResult();

	/// <summary>Does what a user does, on the thread of the app.</summary>
	public Task Do(Func<Task> action) => ui.Run(action);

	/// <summary>
	/// Waits until the app shows what the condition expects. It is looked at again whenever the app has done something
	/// on its thread, since everything it shows changes there.
	/// </summary>
	public async Task<T> Shows<T>(Func<T> read, Func<T, bool> condition)
	{
		using var hangGuard = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		hangGuard.CancelAfter(HangGuard);
		while (true)
		{
			// The read is one of the things the thread runs; only what runs after it can change what it read.
			var (value, before) = await ui.Run(() => (read(), ui.Done));
			if (condition(value))
				return value;
			try
			{
				await ui.RunMoreThan(before + 1).WaitAsync(hangGuard.Token);
			}
			catch (OperationCanceledException) when (hangGuard.IsCancellationRequested)
			{
				Assert.Fail($"The app still shows {value}");
			}
		}
	}

	private bool closed;

	/// <summary>
	/// Closes the app as its window does: asked on its thread, which must not wait for the closing. Again does nothing.
	/// </summary>
	public async ValueTask DisposeAsync()
	{
		if (closed)
			return;
		closed = true;
		var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var mayEnd = await ui.Run(() => Main.MayEnd(ended.SetResult)).WaitAsync(HangGuard);
		if (!mayEnd)
			await ended.Task.WaitAsync(HangGuard);
		Assert.True(await ui.Run(() => Main.MayEnd(() => Assert.Fail("The app was ended twice"))));
		ui.Dispose();
	}
}
