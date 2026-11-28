using Avalonia;

namespace Fossegrim.App;

internal static class Program
{
	[STAThread]
	public static int Main(string[] args)
	{
		if (args is [Desktop.RunKeyAutostart.StartServerArgument])
			return Desktop.ThisMachine.StartServer();
		return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
	}

	public static AppBuilder BuildAvaloniaApp() =>
		AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
