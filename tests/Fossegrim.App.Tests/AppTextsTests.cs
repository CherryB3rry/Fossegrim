using System.Collections;
using System.Globalization;
using Fossegrim.App.Texts;

namespace Fossegrim.App.Tests;

public sealed class AppTextsTests
{
	[Fact]
	public void EveryTextExistsInEnglishAndGerman()
	{
		var english = Keys(CultureInfo.InvariantCulture);
		var german = Keys(CultureInfo.GetCultureInfo("de"));

		Assert.NotEmpty(english);
		Assert.Equal(english, german);
	}

	private static SortedSet<string> Keys(CultureInfo culture)
	{
		var set = AppTexts.ResourceManager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!;
		return [.. set.Cast<DictionaryEntry>()
			.Where(entry => !string.IsNullOrWhiteSpace((string?)entry.Value))
			.Select(entry => (string)entry.Key)];
	}
}
