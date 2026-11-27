namespace Fossegrim.Core;

/// <summary>Use case: stop the whole server, not only a bot. Only Owners may; the host does the stopping.</summary>
public sealed class ServerShutdown
{
	/// <returns>Who stops the server.</returns>
	public Result<Requester> Request(Requester by) => by.IsAtLeast(RequesterRole.Owner) ? by : Refusal.Forbidden;
}
