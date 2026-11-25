using Fossegrim.Core.Devices;

namespace Fossegrim.Core.Settings;

/// <summary>Use cases: read and change the server settings. Only Owners may.</summary>
public sealed class ServerSettingsService(IServerSettingsStore store)
{
	private readonly Lock gate = new();

	/// <summary>Returns <c>null</c> when the role is not allowed to read them.</summary>
	public ServerSettings? Read(DeviceRole role) => IsAllowed(role) ? store.Load() : null;

	/// <summary>Returns the new settings, or <c>null</c> when the role is not allowed to change them.</summary>
	/// <param name="change">Called with the current settings. Two changes never run at the same time.</param>
	public ServerSettings? Change(DeviceRole role, Func<ServerSettings, ServerSettings> change)
	{
		if (!IsAllowed(role))
			return null;
		lock (gate)
		{
			var settings = change(store.Load());
			store.Save(settings);
			return settings;
		}
	}

	private static bool IsAllowed(DeviceRole role) => role == DeviceRole.Owner;
}
