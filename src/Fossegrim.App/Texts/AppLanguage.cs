using System.Globalization;
using Avalonia.Data.Converters;
using Fossegrim.Contracts;

namespace Fossegrim.App.Texts;

/// <summary>The language of the app, chosen on this machine. Not the language the bots write in chat.</summary>
public enum AppLanguage
{
	/// <summary>The language the system is set to; English for one the app does not have.</summary>
	System,
	English,
	German,
}

/// <summary>A language the app has texts for, as the app and the bots in chat know it.</summary>
/// <param name="Name">Its name in its own language, so that everyone finds theirs.</param>
internal sealed record KnownLanguage(AppLanguage App, Language Chat, CultureInfo Culture, Func<string> Name);

/// <summary>The languages the app has texts for.</summary>
internal static class AppLanguages
{
	public static IReadOnlyList<KnownLanguage> All { get; } =
	[
		new(AppLanguage.English, Language.English, CultureInfo.GetCultureInfo("en"), () => AppTexts.LanguageEnglish),
		new(AppLanguage.German, Language.German, CultureInfo.GetCultureInfo("de"), () => AppTexts.LanguageGerman),
	];

	/// <summary>The name of an <see cref="AppLanguage"/>.</summary>
	public static IValueConverter Names { get; } = new FuncValueConverter<AppLanguage, string>(Name);

	/// <summary>
	/// From now on every text of the app is in the language. What is shown already stays as it is, until it is shown
	/// again.
	/// </summary>
	/// <param name="system">The language the system is set to; <c>null</c> for the one of the operating system.</param>
	public static void Apply(AppLanguage language, CultureInfo? system) => AppTexts.Culture = Of(language)?.Culture ?? system;

	public static string Name(AppLanguage language) => Of(language)?.Name() ?? AppTexts.AppLanguageSystem;

	/// <returns><c>null</c> for <see cref="AppLanguage.System"/>.</returns>
	private static KnownLanguage? Of(AppLanguage language) => All.SingleOrDefault(known => known.App == language);
}
