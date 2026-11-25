using System.Text.Json.Serialization;

namespace Fossegrim.Contracts;

/// <summary>Answer of <c>GET</c> and <c>PUT /api/v1/server/settings</c>.</summary>
public sealed record ServerSettingsResponse(NetworkAccessResponse NetworkAccess);

/// <param name="Enabled">The setting. It takes effect on the next start of the server.</param>
/// <param name="Active">Whether the running server is reachable from the network.</param>
/// <param name="SetAtStart">
/// Whether the listen address was given to the server on its start. It then decides instead of the setting.
/// </param>
public sealed record NetworkAccessResponse(bool Enabled, bool Active, bool SetAtStart);

/// <summary>Body of <c>PUT /api/v1/server/settings</c>. What is missing stays as it is.</summary>
public sealed record ServerSettingsRequest(NetworkAccessRequest? NetworkAccess);

public sealed record NetworkAccessRequest([property: JsonRequired] bool Enabled);
