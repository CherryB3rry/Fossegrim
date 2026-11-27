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

	public Result<ServerSettings> Read(Requester by) => by.IsAtLeast(RequesterRole.Owner) ? store.Load() : Refusal.Forbidden;

	/// <summary>Returns the new settings. Two changes never run at the same time.</summary>
	public Result<ServerSettings> Change(ServerSettingsChange change, Requester by)
	{
		if (!by.IsAtLeast(RequesterRole.Owner))
			return Refusal.Forbidden;
		if (change.PlaylistLimit is < 1 or > ServerSettings.MaxPlaylistLimit)
			return Refusal.InvalidPlaylistLimit;
		lock (gate)
		{
			var settings = change.AppliedTo(store.Load());
			store.Save(settings);
			logLevel.Set(settings.LogLevel);
			return settings;
		}
	}
}

/// <summary>What changes of the server settings. <c>null</c> keeps what it is.</summary>
public sealed record ServerSettingsChange(bool? NetworkAccess = null, ServerLogLevel? LogLevel = null, int? PlaylistLimit = null)
{
	internal ServerSettings AppliedTo(ServerSettings settings) => new(
		NetworkAccess ?? settings.NetworkAccess,
		LogLevel ?? settings.LogLevel,
		PlaylistLimit ?? settings.PlaylistLimit);
}
