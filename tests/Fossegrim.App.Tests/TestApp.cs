using Fossegrim.App.Bots;
using Fossegrim.App.Pairing;

namespace Fossegrim.App.Tests;

/// <summary>
/// The app as its user sees it, without drawing it: the view models of its pages. Everything they change is done on
/// one thread of their own, as on the UI thread of the real app.
/// </summary>
internal sealed class TestApp : IAsyncDisposable
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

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
	/// <param name="time">The clock of the app; that of the machine when <c>null</c>.</param>
	/// <param name="desktop">How the app runs the server on this machine; <c>null</c> for an app without it.</param>
	public static async Task<TestApp> Start(string directory, MemoryKeyStore keyStore, bool privateFileFallback = true,
		TimeProvider? time = null, Desktop.DesktopEnvironment? desktop = null)
	{
		var ui = new SerialUiThread();
		var environment = new AppEnvironment(directory, keyStore, privateFileFallback, ui, "Test PC",
			// Again and again at once, so that no test waits for the app.
			_ => TimeSpan.FromMilliseconds(20))
		{
			Time = time ?? TimeProvider.System,
			Desktop = desktop,
		};
		var main = await ui.Run(() => new MainViewModel(environment));
		await ui.Run(main.StartAsync);
		return new TestApp(ui, main);
	}

	/// <summary>Reads what the app shows, on its thread.</summary>
	public T Read<T>(Func<T> read) => ui.Run(read).GetAwaiter().GetResult();

	/// <summary>Does what a user does, on the thread of the app.</summary>
	public Task Do(Func<Task> action) => ui.Run(action);

	/// <summary>Waits until the app shows what the condition expects.</summary>
	public async Task<T> Shows<T>(Func<T> read, Func<T, bool> condition)
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		patience.CancelAfter(Patience);
		while (true)
		{
			var value = Read(read);
			if (condition(value))
				return value;
			try
			{
				await Task.Delay(10, patience.Token);
			}
			catch (OperationCanceledException) when (patience.IsCancellationRequested)
			{
				Assert.Fail($"The app still shows {value}");
			}
		}
	}

	private bool closed;

	/// <summary>Closes the app. Again does nothing.</summary>
	public async ValueTask DisposeAsync()
	{
		if (closed)
			return;
		closed = true;
		await ui.Run(Main.DisposeAsync().AsTask);
		ui.Dispose();
	}
}
