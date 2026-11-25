namespace Fossegrim.Core.Bots;

/// <summary>
/// One attempt to connect and the connection it leads to. Messages carry it, so that the bot can tell
/// what belongs to the current connection from what is left of an earlier one.
/// </summary>
internal sealed class ConnectionAttempt
{
	private readonly CancellationTokenSource cancellation = new();

	public CancellationToken Cancelled => cancellation.Token;

	/// <summary>Does not wait for those who are told.</summary>
	public void Cancel() => _ = cancellation.CancelAsync();
}
