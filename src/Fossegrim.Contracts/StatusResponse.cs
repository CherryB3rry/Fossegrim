using System.Text.Json.Serialization;

namespace Fossegrim.Contracts;

/// <summary>Answer of <c>GET /api/v1/status</c>. Readable without a token, so it contains no secrets.</summary>
public sealed record StatusResponse(string Version, SetupState Setup);

[JsonConverter(typeof(JsonStringEnumConverter<SetupState>))]
public enum SetupState
{
	/// <summary>No device has ever been paired with this server.</summary>
	[JsonStringEnumMemberName("notPaired")]
	NotPaired,

	[JsonStringEnumMemberName("paired")]
	Paired,
}
