namespace Fossegrim.App;

/// <summary>The thread that view models live on. What the server pushes is handed over to it.</summary>
public interface IUiThread
{
	void Post(Action action);
}
