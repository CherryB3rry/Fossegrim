namespace Fossegrim.Core.Devices;

/// <summary>Use cases for pairing: hand out one-time codes and exchange them for device tokens.</summary>
public sealed class PairingService(IDeviceStore store, DeviceService devices, TimeProvider time)
{
	private const int FailuresUntilPause = 5;
	private static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(1);

	private readonly Lock gate = new();

	// Timestamps of the failures within the last window, oldest first. Guarded by the gate.
	// Monotonic, so that setting the system clock does not change the pause.
	private readonly Queue<long> recentFailures = new();

	/// <summary>
	/// Creates the Owner code for the first device, or returns <c>null</c> when a device was paired before.
	/// Replaces all earlier codes, so that a link printed by an earlier start stops working.
	/// </summary>
	public string? CreateFirstOwnerCode()
	{
		if (store.AnyDeviceEverPaired)
			return null;
		store.RemoveAllCodes();
		return CreateCode(DeviceRole.Owner);
	}

	/// <summary>Creates a code and returns it in the form people type it in.</summary>
	public string CreateCode(DeviceRole role) => Issue(role).Text;

	/// <summary>A code that a paired device hands to another device. Only Owners may.</summary>
	public Result<IssuedPairingCode> CreateCode(DeviceRole role, Requester by) =>
		by.IsAtLeast(RequesterRole.Owner) ? Issue(role) : Refusal.Forbidden;

	private IssuedPairingCode Issue(DeviceRole role)
	{
		var now = time.GetUtcNow();
		var text = PairingCode.CreateText();
		var expiresAt = now + PairingCode.Lifetime;
		store.RemoveExpiredCodes(now);
		store.AddCode(new PairingCode(PairingCode.HashOf(text), role, expiresAt, Failures: 0));
		return new IssuedPairingCode(text, role, expiresAt);
	}

	/// <summary>Exchanges a code for a paired device, which is from then on identified by the hash of its token.</summary>
	public PairingResult Pair(string code, string deviceName, string tokenHash)
	{
		if (!Device.IsValidName(deviceName))
			return new PairingResult.InvalidDeviceName();

		lock (gate)
		{
			var now = time.GetUtcNow();
			if (PauseLeft() is { } pause)
				return new PairingResult.Paused(pause);

			var codeHash = PairingCode.HashOf(code);
			if (store.FindCode(codeHash) is not { } known || !known.IsUsable(now))
				return Fail();

			// The first device ever is the Owner, whatever code it used: without an Owner nobody could set up the server.
			var role = store.AnyDeviceEverPaired ? known.Role : DeviceRole.Owner;
			var device = new Device(Guid.NewGuid(), deviceName.Trim(), role, now, LastSeen: now);
			if (!store.TryCompletePairing(codeHash, device, tokenHash))
				return Fail();
			devices.Added();
			return new PairingResult.Paired(device);
		}
	}

	private TimeSpan? PauseLeft()
	{
		while (recentFailures.TryPeek(out var oldest) && time.GetElapsedTime(oldest) >= FailureWindow)
			recentFailures.Dequeue();
		return recentFailures.Count < FailuresUntilPause ? null : FailureWindow - time.GetElapsedTime(recentFailures.Peek());
	}

	private PairingResult.InvalidCode Fail()
	{
		recentFailures.Enqueue(time.GetTimestamp());
		// A wrong code does not say which code was meant, so it counts against all of them.
		store.CountFailureOnAllCodes();
		return new PairingResult.InvalidCode();
	}
}

/// <summary>A new pairing code in the form people type it in. Only this once is it known in clear text.</summary>
public sealed record IssuedPairingCode(string Text, DeviceRole Role, DateTimeOffset ExpiresAt);

public abstract record PairingResult
{
	private PairingResult() { }

	public sealed record Paired(Device Device) : PairingResult;

	/// <summary>Wrong, used, expired or invalidated. Deliberately without saying which.</summary>
	public sealed record InvalidCode : PairingResult;

	public sealed record InvalidDeviceName : PairingResult;

	/// <summary>Too many failures in a short time. The code was not looked at.</summary>
	public sealed record Paused(TimeSpan RetryAfter) : PairingResult;
}
