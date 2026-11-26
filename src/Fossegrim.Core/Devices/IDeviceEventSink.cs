namespace Fossegrim.Core.Devices;

/// <summary>Port: tells Owners that the devices have changed, and cuts off devices that were revoked.</summary>
public interface IDeviceEventSink
{
	/// <summary>
	/// Called in the order of the changes. Must neither block nor throw, and must hand the list only to Owners.
	/// </summary>
	void Publish(DeviceList devices);

	/// <summary>Closes what the device still has open, right after it was removed. Must neither block nor throw.</summary>
	void Revoked(Guid deviceId);
}
