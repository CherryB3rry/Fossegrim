using CommunityToolkit.Mvvm.ComponentModel;
using Fossegrim.App.Pairing;

namespace Fossegrim.App.Bots;

/// <summary>The bots of the paired server with their connection state, kept up to date by the events of the server.</summary>
internal sealed partial class BotListViewModel(PairedServer server, AppEnvironment environment) : ObservableObject, IAsyncDisposable
{
	public void Start()
	{
	}

	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
