namespace Fossegrim.Core;

/// <summary>Who asks for something, whatever way the request came in.</summary>
/// <param name="Id">Stays the same when the name changes.</param>
public sealed record Requester(string Id, string Name, RequesterRole Role)
{
	/// <summary>Whether the role of the requester allows what needs at least this role.</summary>
	public bool IsAtLeast(RequesterRole minimum) => Role >= minimum;
}

/// <summary>Ordered: a higher role may do everything a lower one may.</summary>
public enum RequesterRole
{
	/// <summary>A TeamSpeak user who is not a DJ.</summary>
	Listener,

	/// <summary>A TeamSpeak user who may control the music.</summary>
	DJ,
	Operator,
	Owner,
}
