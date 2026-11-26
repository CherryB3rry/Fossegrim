namespace Fossegrim.Core.Devices;

/// <summary>A paired device. Its token is not part of it; the core only knows the hash.</summary>
/// <param name="LastSeen">When the device last used its token, accurate to <see cref="LastSeenResolution"/>.</param>
public sealed record Device(Guid Id, string Name, DeviceRole Role, DateTimeOffset CreatedAt, DateTimeOffset LastSeen)
{
	public const int MaxNameLength = 64;

	/// <summary>"Last seen" is only written again once it is this old, not with every request.</summary>
	public static readonly TimeSpan LastSeenResolution = TimeSpan.FromMinutes(5);

	internal static bool IsValidName(string name) =>
		!string.IsNullOrWhiteSpace(name) && name.Length <= MaxNameLength && !name.Any(char.IsControl);
}

public enum DeviceRole
{
	Operator,
	Owner,
}
