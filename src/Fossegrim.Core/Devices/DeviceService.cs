namespace Fossegrim.Core.Devices;

/// <summary>Use cases: Owners see, rename, promote and revoke the paired devices.</summary>
public sealed class DeviceService(IDeviceStore store, IDeviceEventSink events)
{
	private readonly Lock gate = new();

	// Guarded by the gate, like every change of the list, so that versions follow the order of the changes.
	private long version = 1;

	public Result<DeviceList> List(Requester by)
	{
		if (!by.IsAtLeast(RequesterRole.Owner))
			return Refusal.Forbidden;
		lock (gate)
			return Current();
	}

	/// <summary>The device that asks, with its role as it is now. Every device may know it.</summary>
	public Result<Device> Own(Requester by)
	{
		if (!by.IsAtLeast(RequesterRole.Operator))
			return Refusal.Forbidden;
		return Guid.TryParse(by.Id, out var id) && store.FindDevice(id) is { } device ? device : Refusal.DeviceNotFound;
	}

	/// <summary>Renames a device or promotes it to Owner.</summary>
	public Result<Device> Change(Guid id, DeviceChange change, Requester by)
	{
		if (!by.IsAtLeast(RequesterRole.Owner))
			return Refusal.Forbidden;
		if (change.Name is { } name && !Device.IsValidName(name))
			return Refusal.InvalidDeviceName;
		lock (gate)
		{
			if (store.FindDevice(id) is not { } device)
				return Refusal.DeviceNotFound;
			if (device.Role == DeviceRole.Owner && change.Role == DeviceRole.Operator)
				return Refusal.OwnerCannotBeDemoted;
			var changed = device with { Name = change.Name?.Trim() ?? device.Name, Role = change.Role ?? device.Role };
			if (changed == device)
				return device;
			if (!store.UpdateDevice(changed))
				return Refusal.DeviceNotFound;
			PublishChange();
			return changed;
		}
	}

	/// <summary>
	/// Removes a device. Its token stops working and what it still has open is closed.
	/// The last Owner stays, so that the server can still be managed from a device.
	/// </summary>
	public Result<Device> Revoke(Guid id, Requester by)
	{
		if (!by.IsAtLeast(RequesterRole.Owner))
			return Refusal.Forbidden;
		lock (gate)
		{
			if (store.FindDevice(id) is not { } device)
				return Refusal.DeviceNotFound;
			if (device.Role == DeviceRole.Owner && store.AllDevices().Count(other => other.Role == DeviceRole.Owner) == 1)
				return Refusal.LastOwner;
			if (!store.RemoveDevice(id))
				return Refusal.DeviceNotFound;
			events.Revoked(id);
			PublishChange();
			return device;
		}
	}

	/// <summary>Called once a new device has been paired.</summary>
	internal void Added()
	{
		lock (gate)
			PublishChange();
	}

	private DeviceList Current() => new(version, store.AllDevices());

	private void PublishChange()
	{
		version++;
		events.Publish(Current());
	}
}

/// <summary>What changes of a device. <c>null</c> keeps what it is.</summary>
public sealed record DeviceChange(string? Name, DeviceRole? Role);

/// <summary>Every paired device, in the order they were paired.</summary>
/// <param name="Version">Grows with every change of the list. A device that is seen again does not change it.</param>
public sealed record DeviceList(long Version, IReadOnlyList<Device> Devices);
