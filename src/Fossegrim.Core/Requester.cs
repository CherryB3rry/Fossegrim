namespace Fossegrim.Core;

/// <summary>Who asks for something, whatever way the request came in.</summary>
/// <param name="Id">Stays the same when the name changes.</param>
public sealed record Requester(string Id, string Name, RequesterRole Role);

/// <summary>Ordered: a higher role may do everything a lower one may.</summary>
public enum RequesterRole
{
	Operator,
	Owner,
}
