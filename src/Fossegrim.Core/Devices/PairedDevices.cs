namespace Fossegrim.Core.Devices;

/// <summary>Use cases: what is known about the devices that are paired with this server.</summary>
public sealed class PairedDevices(IDeviceStore store, TimeProvider time)
{
	/// <summary>
	/// Whether any device has ever been paired, even if it was revoked since; <c>null</c> when the devices cannot be read,
	/// so the server is not healthy.
	/// </summary>
	public bool? AnyEverPaired => store.AnyDeviceEverPairedIfReadable;

	/// <summary>The device that uses this token, or <c>null</c> when there is none. The device counts as seen now.</summary>
	public Device? Authenticate(string tokenHash)
	{
		if (store.FindDevice(tokenHash) is not { } device)
			return null;
		var now = time.GetUtcNow();
		// Coarse on purpose: a request that comes soon after the last one writes nothing.
		return now - device.LastSeen >= Device.LastSeenResolution && MarkSeen(device.Id, now)
			? device with { LastSeen = now }
			: device;
	}

	/// <summary>The device was there until now, for example on a connection that has just ended.</summary>
	public void Seen(Guid id) => MarkSeen(id, time.GetUtcNow());

	/// <summary>The device as it is now; <c>null</c> when it is no longer paired.</summary>
	public Device? Find(Guid id) => store.FindDevice(id);

	private bool MarkSeen(Guid id, DateTimeOffset now) =>
		store.UpdateLastSeen(id, now, staleAt: now - Device.LastSeenResolution);
}
