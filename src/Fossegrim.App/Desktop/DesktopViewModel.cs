using CommunityToolkit.Mvvm.ComponentModel;

namespace Fossegrim.App.Desktop;

/// <summary>The server that the app runs on this machine. Lives on the UI thread.</summary>
internal sealed partial class DesktopViewModel(LocalServer server) : ObservableObject
{
	public LocalServer Server { get; } = server;

	[ObservableProperty]
	public partial bool IsRunning { get; private set; }

	/// <inheritdoc cref="LocalServer.EnsureRunning"/>
	public async Task EnsureRunning()
	{
		await Server.EnsureRunning(CancellationToken.None);
		IsRunning = true;
	}
}
