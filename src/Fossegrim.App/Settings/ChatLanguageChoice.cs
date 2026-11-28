using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.Contracts;

namespace Fossegrim.App.Settings;

/// <summary>One language the bots can write in chat, as a radio button on the page of the server settings.</summary>
internal sealed class ChatLanguageChoice(ServerSettingsViewModel page, Language language, string name) : ObservableObject
{
	public string Name => name;

	/// <summary>Only the one that is checked changes the language.</summary>
	public bool IsChosen
	{
		get => page.ChatLanguage == language;
		set
		{
			if (value)
				page.ChatLanguage = language;
		}
	}

	public IAsyncRelayCommand Save => page.SaveCommand;

	public void ChatLanguageChanged() => OnPropertyChanged(nameof(IsChosen));
}
