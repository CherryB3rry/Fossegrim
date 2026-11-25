namespace Fossegrim.Core.Devices;

/// <summary>A paired device. Its token is not part of it; the core only knows the hash.</summary>
public sealed record Device(Guid Id, string Name, DeviceRole Role, DateTimeOffset CreatedAt)
{
	public const int MaxNameLength = 64;

	internal static bool IsValidName(string name) =>
		!string.IsNullOrWhiteSpace(name) && name.Length <= MaxNameLength && !name.Any(char.IsControl);
}

public enum DeviceRole
{
	Operator,
	Owner,
}
