namespace Fossegrim.Core.Devices;

/// <summary>Port: keeps paired devices and open pairing codes across restarts.</summary>
public interface IDeviceStore
{
	/// <summary>Whether any device has ever been paired, even if it was revoked since.</summary>
	bool AnyDeviceEverPaired { get; }

	/// <summary>
	/// Like <see cref="AnyDeviceEverPaired"/>, but <c>null</c> when the store cannot be read, instead of an error.
	/// The store reports why on its own.
	/// </summary>
	bool? AnyDeviceEverPairedIfReadable { get; }

	Device? FindDevice(string tokenHash);

	Device? FindDevice(Guid id);

	/// <summary>All paired devices, in the order they were paired.</summary>
	IReadOnlyList<Device> AllDevices();

	/// <summary>Changes name and role of a device. Returns <c>false</c> when it is not paired (anymore).</summary>
	bool UpdateDevice(Device device);

	/// <summary>Returns <c>false</c> when the device is not paired (anymore).</summary>
	bool RemoveDevice(Guid id);

	/// <summary>
	/// Sets when the device was last seen, but only if the time stored so far is <paramref name="staleAt"/> or earlier.
	/// Returns whether it was set.
	/// </summary>
	bool UpdateLastSeen(Guid id, DateTimeOffset seen, DateTimeOffset staleAt);

	void AddCode(PairingCode code);

	PairingCode? FindCode(string codeHash);

	void RemoveAllCodes();

	void RemoveExpiredCodes(DateTimeOffset now);

	/// <summary>Adds one to the failures of every open code.</summary>
	void CountFailureOnAllCodes();

	/// <summary>
	/// Uses up a code and adds the device that was paired with it, both or neither.
	/// Returns <c>false</c> when the code does not exist (anymore).
	/// </summary>
	bool TryCompletePairing(string codeHash, Device device, string tokenHash);
}
