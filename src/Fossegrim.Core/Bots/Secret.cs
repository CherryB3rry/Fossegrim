namespace Fossegrim.Core.Bots;

/// <summary>A value that must not be shown or logged. Its text form does not contain it.</summary>
public sealed class Secret(string value)
{
	public bool IsEmpty => value.Length == 0;

	/// <summary>Only for the place that really needs the value.</summary>
	public string Reveal() => value;

	public override string ToString() => "***";
}
