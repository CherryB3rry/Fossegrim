using Avalonia.Threading;

namespace Fossegrim.App;

internal sealed class AvaloniaUiThread : IUiThread
{
	public void Post(Action action) => Dispatcher.UIThread.Post(action);
}
