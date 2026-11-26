namespace Fossegrim.Core.Devices;

/// <summary>Use cases: what is known about the devices that are paired with this server.</summary>
public sealed class PairedDevices(IDeviceStore store)
{
	/// <summary>Whether any device has ever been paired, even if it was revoked since.</summary>
	public bool AnyEverPaired => store.AnyDeviceEverPaired;

	public Device? FindByTokenHash(string tokenHash) => store.FindDevice(tokenHash);

	/// <summary>The device as it is now; <c>null</c> when it is no longer paired.</summary>
	public Device? Find(Guid id) => store.FindDevice(id);
}
