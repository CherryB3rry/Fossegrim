using System.Globalization;
using Avalonia.Data.Converters;

namespace Fossegrim.App.Texts;

/// <summary>The language of the app, chosen on this machine. Not the language the bots write in chat.</summary>
public enum AppLanguage
{
	/// <summary>The language the system is set to; English for one the app does not have.</summary>
	System,
	English,
	German,
}

internal static class AppLanguages
{
	/// <summary>
	/// From now on every text of the app is in the language. What is shown already stays as it is, until it is shown
	/// again.
	/// </summary>
	/// <param name="system">The language the system is set to; <c>null</c> for the one of the operating system.</param>
	public static void Apply(AppLanguage language, CultureInfo? system) => AppTexts.Culture = language switch
	{
		AppLanguage.English => CultureInfo.GetCultureInfo("en"),
		AppLanguage.German => CultureInfo.GetCultureInfo("de"),
		_ => system,
	};
}

/// <summary>The names of the languages, each in its own language, so that everyone finds theirs.</summary>
internal static class LanguageNames
{
	/// <summary>The name of an <see cref="AppLanguage"/>.</summary>
	public static IValueConverter Converter { get; } = new FuncValueConverter<AppLanguage, string>(Of);

	public static string Of(AppLanguage language) => language switch
	{
		AppLanguage.English => AppTexts.LanguageEnglish,
		AppLanguage.German => AppTexts.LanguageGerman,
		_ => AppTexts.AppLanguageSystem,
	};
}
