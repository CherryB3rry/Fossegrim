using System.Text.Json.Serialization;

namespace Fossegrim.Contracts;

/// <summary>Answer of <c>GET /api/v1/status</c>. Readable without a token, so it contains no secrets.</summary>
/// <param name="Setup"><c>null</c> when the server cannot tell, because it is unhealthy.</param>
public sealed record StatusResponse(string Version, Health Health, SetupState? Setup, BotCount Bots);

[JsonConverter(typeof(JsonStringEnumConverter<Health>))]
public enum Health
{
	[JsonStringEnumMemberName("healthy")]
	Healthy,

	/// <summary>The server runs, but cannot read its data. Its log says why.</summary>
	[JsonStringEnumMemberName("unhealthy")]
	Unhealthy,
}

[JsonConverter(typeof(JsonStringEnumConverter<SetupState>))]
public enum SetupState
{
	/// <summary>No device has ever been paired with this server.</summary>
	[JsonStringEnumMemberName("notPaired")]
	NotPaired,

	[JsonStringEnumMemberName("paired")]
	Paired,
}

/// <param name="Connected">The bots that are on their TeamSpeak server.</param>
public sealed record BotCount(int Total, int Connected);
