using Fossegrim.App.Connection;
using Fossegrim.App.Texts;

namespace Fossegrim.App;

/// <summary>Runs what the user asked for. What goes wrong is shown to the user, not thrown.</summary>
internal static class UserAction
{
	/// <summary>Runs requests to the server.</summary>
	/// <param name="show">Shows what went wrong, in the language of the app.</param>
	/// <param name="closed">Once the page is closed, what is cancelled because of it is not shown.</param>
	/// <param name="busy">Told <c>true</c> before and <c>false</c> after, if given.</param>
	public static async Task Request(Func<Task> request, Action<string> show, CancellationToken closed,
		Action<bool>? busy = null)
	{
		busy?.Invoke(true);
		try
		{
			await request();
		}
		catch (OperationCanceledException) when (closed.IsCancellationRequested)
		{
		}
		catch (Exception e) when (e is HttpRequestException or ServerProblemException or TaskCanceledException)
		{
			show(ProblemText(e));
		}
		finally
		{
			busy?.Invoke(false);
		}
	}

	/// <summary>Runs work whose problems are of one kind.</summary>
	/// <param name="show">Shows the problem.</param>
	/// <param name="busy">Told <c>true</c> before and <c>false</c> after, if given.</param>
	public static async Task Run<TProblem>(Func<Task> work, Action<TProblem> show, Action<bool>? busy = null)
		where TProblem : Exception
	{
		busy?.Invoke(true);
		try
		{
			await work();
		}
		catch (TProblem e)
		{
			show(e);
		}
		finally
		{
			busy?.Invoke(false);
		}
	}

	/// <summary>What to tell the user about a request to the server that failed.</summary>
	public static string ProblemText(Exception e) => e switch
	{
		ServerProblemException { Status: System.Net.HttpStatusCode.Forbidden } => AppTexts.ActionForbidden,
		ServerProblemException { Detail: { } detail } => string.Format(AppTexts.Culture, AppTexts.ActionRefused, detail),
		_ => AppTexts.ActionUnreachable,
	};
}
