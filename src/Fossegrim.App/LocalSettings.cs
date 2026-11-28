using System.Text.Json;
using System.Text.Json.Serialization;
using Fossegrim.App.Secrets;
using Fossegrim.App.Texts;

namespace Fossegrim.App;

/// <summary>
/// What the user sets in the app for this machine only, in a file of the app: the language of the app. Settings of the
/// server are kept by the server.
/// </summary>
internal sealed class LocalSettings(string directory)
{
	private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web)
	{
		Converters = { new JsonStringEnumConverter<AppLanguage>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
	};

	private string SettingsFile => Path.Combine(directory, "settings.json");

	/// <returns>The language of the system, when none was chosen or the file cannot be read.</returns>
	public AppLanguage LoadLanguage()
	{
		try
		{
			return File.Exists(SettingsFile)
				&& JsonSerializer.Deserialize<Saved>(File.ReadAllText(SettingsFile), Json) is { } saved
				? saved.Language
				: AppLanguage.System;
		}
		catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
		{
			return AppLanguage.System;
		}
	}

	/// <exception cref="IOException"/>
	/// <exception cref="UnauthorizedAccessException"/>
	public void SaveLanguage(AppLanguage language) => PrivateFile.Write(SettingsFile, JsonSerializer.Serialize(new Saved(language), Json));

	private sealed record Saved(AppLanguage Language);
}
