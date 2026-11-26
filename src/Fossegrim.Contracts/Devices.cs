namespace Fossegrim.Contracts;

/// <summary>Body of <c>POST /api/v1/pairing-codes</c>.</summary>
/// <param name="Role">The role of the device that pairs with the code. <c>null</c> for an Operator.</param>
public sealed record CreatePairingCodeRequest(DeviceRole? Role);

/// <summary>Answer of <c>POST /api/v1/pairing-codes</c>. The code works once.</summary>
/// <param name="Link">The pairing link with address, code and certificate fingerprint, for the device that pairs.</param>
public sealed record PairingCodeResponse(string Code, DeviceRole Role, DateTimeOffset ExpiresAt, string Link);

/// <summary>Answer of <c>GET /api/v1/devices</c>: every paired device, in the order they were paired.</summary>
/// <param name="Version">
/// Grows with every change of the list while the server runs. <c>DevicesChanged</c> carries it as well.
/// </param>
public sealed record DeviceList(long Version, IReadOnlyList<PairedDevice> Devices);

/// <summary>A paired device. Its token is never shown again after pairing.</summary>
/// <param name="LastSeen">When the device last used its token, accurate to a few minutes.</param>
public sealed record PairedDevice(Guid Id, string Name, DeviceRole Role, DateTimeOffset PairedAt, DateTimeOffset LastSeen);

/// <summary>Body of <c>PATCH /api/v1/devices/{id}</c>. What is <c>null</c> stays as it is.</summary>
/// <param name="Role"><c>owner</c> promotes the device. An Owner cannot be made an Operator again.</param>
public sealed record ChangeDeviceRequest(string? Name, DeviceRole? Role);
