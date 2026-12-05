using System.Text.Json;
using System.Text.Json.Serialization;
using Fossegrim.App.Secrets;
using Fossegrim.App.Texts;

namespace Fossegrim.App;

/// <summary>
/// What the user sets in the app for this machine only, in a file of the app: the language of the app, and whether the
/// server on this machine stops when the app closes. Settings of the server are kept by the server.
/// </summary>
internal sealed class LocalSettings(string directory)
{
	private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web)
	{
		Converters = { new JsonStringEnumConverter<AppLanguage>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
	};

	private string SettingsFile => Path.Combine(directory, "settings.json");

	/// <returns>The settings as they were kept; those of a fresh app when there are none or the file cannot be read.</returns>
	public AppSettings Load()
	{
		try
		{
			return File.Exists(SettingsFile)
				&& JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsFile), Json) is { } saved
				? saved
				: new AppSettings();
		}
		catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
		{
			return new AppSettings();
		}
	}

	/// <exception cref="IOException"/>
	/// <exception cref="UnauthorizedAccessException"/>
	public void Save(AppSettings settings) => PrivateFile.Write(SettingsFile, JsonSerializer.Serialize(settings, Json));
}

/// <summary>The settings of the app on this machine.</summary>
/// <param name="Language">The language of the app; the one of the system unless the user chose another one.</param>
/// <param name="StopServerOnClose">
/// Whether closing the app also stops the server on this machine, which otherwise keeps running so that the bot plays
/// without the app. Never a server on another machine.
/// </param>
internal sealed record AppSettings(AppLanguage Language = AppLanguage.System, bool StopServerOnClose = false);
