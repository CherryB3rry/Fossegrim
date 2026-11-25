using System.Text.Json.Serialization;

namespace Fossegrim.Contracts;

/// <summary>Body of <c>POST /api/v1/pairing</c>.</summary>
public sealed record PairingRequest(string? Code, string? DeviceName);

/// <summary>Answer of <c>POST /api/v1/pairing</c>. The token cannot be read again later.</summary>
public sealed record PairingResponse(Guid DeviceId, string Token, DeviceRole Role);

[JsonConverter(typeof(JsonStringEnumConverter<DeviceRole>))]
public enum DeviceRole
{
	[JsonStringEnumMemberName("operator")]
	Operator,

	[JsonStringEnumMemberName("owner")]
	Owner,
}
