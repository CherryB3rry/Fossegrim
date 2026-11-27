using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fossegrim.Contracts;

/// <summary>Answer of <c>GET</c> and <c>PUT /api/v1/server/settings</c>.</summary>
public sealed record ServerSettingsResponse(NetworkAccessResponse NetworkAccess, LoggingSettings Logging, PlaylistSettings Playlists);

/// <param name="Enabled">The setting. It takes effect on the next start of the server.</param>
/// <param name="Active">Whether the running server is reachable from the network.</param>
/// <param name="SetAtStart">
/// Whether the listen address was given to the server on its start. It then decides instead of the setting.
/// </param>
public sealed record NetworkAccessResponse(bool Enabled, bool Active, bool SetAtStart);

/// <summary>Body of <c>PUT /api/v1/server/settings</c>. What is missing stays as it is.</summary>
public sealed record ServerSettingsRequest(NetworkAccessRequest? NetworkAccess, LoggingSettings? Logging, PlaylistSettings? Playlists);

public sealed record NetworkAccessRequest([property: JsonRequired] bool Enabled);

/// <param name="Level">
/// How much the server and TeamSpeak connections log; takes effect at once. Logs of .NET itself only show warnings and errors.
/// </param>
public sealed record LoggingSettings([property: JsonRequired] ServerLogLevel Level);

/// <param name="Limit">How many tracks a playlist adds at most, 1 to 1000; 100 at first. Takes effect with the next playlist.</param>
public sealed record PlaylistSettings([property: JsonRequired, JsonNumberHandling(JsonNumberHandling.Strict)] int Limit);

[JsonConverter(typeof(ServerLogLevelConverter))]
public enum ServerLogLevel
{
	Trace,
	Debug,
	Information,
	Warning,
	Error,
	Critical,
}

/// <summary>
/// Only the lower-case names. .NET's converter for enums would also take numbers and lists of names, which stand for
/// levels that do not exist.
/// </summary>
public sealed class ServerLogLevelConverter : JsonConverter<ServerLogLevel>
{
	private static readonly Dictionary<string, ServerLogLevel> Levels = Enum.GetValues<ServerLogLevel>().ToDictionary(NameOf);

	public override ServerLogLevel Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
		reader.TokenType == JsonTokenType.String && Levels.TryGetValue(reader.GetString()!, out var level)
			? level
			: throw new JsonException("Unknown log level.");

	public override void Write(Utf8JsonWriter writer, ServerLogLevel value, JsonSerializerOptions options) =>
		writer.WriteStringValue(NameOf(value));

	private static string NameOf(ServerLogLevel level) => level.ToString().ToLowerInvariant();
}
