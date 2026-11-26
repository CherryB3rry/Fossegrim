using Fossegrim.Core.Devices;

namespace Fossegrim.Core.Settings;

/// <summary>Use cases: read and change the server settings. Only Owners may.</summary>
public sealed class ServerSettingsService(IServerSettingsStore store, ILogLevelSwitch logLevel)
{
	private readonly Lock gate = new();

	/// <summary>Puts the stored settings that work at runtime into effect. Called once on start.</summary>
	public void Start()
	{
		lock (gate)
			logLevel.Set(store.Load().LogLevel);
	}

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
			logLevel.Set(settings.LogLevel);
			return settings;
		}
	}

	private static bool IsAllowed(DeviceRole role) => role == DeviceRole.Owner;
}
