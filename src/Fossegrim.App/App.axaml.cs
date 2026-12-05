using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Fossegrim.App.Secrets;
using Fossegrim.App.Views;

namespace Fossegrim.App;

public sealed class App : Application
{
	private MainViewModel? main;

	public override void Initialize() => AvaloniaXamlLoader.Load(this);

	public override void OnFrameworkInitializationCompleted()
	{
		if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
		{
			main = new MainViewModel(new AppEnvironment(
				AppDirectory.OfThisUser(),
				OperatingSystemKeyStore.OfThisMachine(),
				OperatingSystemKeyStore.AllowsPrivateFile,
				new AvaloniaUiThread(),
				Environment.MachineName,
				ReconnectDelay)
			{
				Desktop = Desktop.ThisMachine.Desktop(),
			});
			desktop.MainWindow = new MainWindow { DataContext = main };
			// Waiting here would hold up the UI thread, which the closing needs; the app ends once it is done.
			desktop.ShutdownRequested += (_, request) => request.Cancel = !main.MayEnd(() => desktop.Shutdown());
			_ = main.StartAsync();
		}
		base.OnFrameworkInitializationCompleted();
	}

	/// <summary>At once, then less and less often, but never giving up.</summary>
	private static TimeSpan ReconnectDelay(int attempt) => attempt switch
	{
		0 => TimeSpan.Zero,
		1 => TimeSpan.FromSeconds(2),
		2 => TimeSpan.FromSeconds(5),
		_ => TimeSpan.FromSeconds(10),
	};
}
