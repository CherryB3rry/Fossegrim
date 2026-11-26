namespace Fossegrim.Core.Devices;

/// <summary>Port: keeps paired devices and open pairing codes across restarts.</summary>
public interface IDeviceStore
{
	/// <summary>Whether any device has ever been paired, even if it was revoked since.</summary>
	bool AnyDeviceEverPaired { get; }

	Device? FindDevice(string tokenHash);

	Device? FindDevice(Guid id);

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
