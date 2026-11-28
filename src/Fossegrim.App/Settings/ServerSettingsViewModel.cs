using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Connection;
using Fossegrim.App.Texts;
using Fossegrim.Contracts;

namespace Fossegrim.App.Settings;

/// <summary>
/// What applies to every bot of the server, for an Owner to change: the language the bots write in chat. A change is
/// saved at once and takes effect with the next chat message. Lives on the UI thread.
/// </summary>
internal sealed partial class ServerSettingsViewModel : ObservableObject
{
	private readonly ServerApi api;
	private readonly Func<Task> close;
	private readonly CancellationToken stop;
	private bool saving;
	private bool saveAgain;

	public ServerSettingsViewModel(ServerApi api, Func<Task> close, CancellationToken stop)
	{
		this.api = api;
		this.close = close;
		this.stop = stop;
		ChatLanguages = [.. AppLanguages.All.Select(language => new ChatLanguageChoice(this, language.Chat, language.Name()))];
	}

	[ObservableProperty]
	public partial bool IsLoaded { get; private set; }

	/// <summary>The language the bots write in chat.</summary>
	[ObservableProperty]
	public partial Language ChatLanguage { get; set; }

	/// <summary>One for each language the bots can write in.</summary>
	public IReadOnlyList<ChatLanguageChoice> ChatLanguages { get; }

	[ObservableProperty]
	public partial string? Problem { get; private set; }

	public Task LoadAsync()
	{
		Problem = null;
		return UserAction.Request(async () =>
		{
			ChatLanguage = (await api.ServerSettings(stop)).Language.Code;
			IsLoaded = true;
		}, problem => Problem = problem, stop);
	}

	[RelayCommand]
	private Task Close() => close();

	/// <summary>
	/// Saves what the page shows. A change while the last one is still being saved is saved right after it, so that the
	/// server ends up with the last one.
	/// </summary>
	[RelayCommand(AllowConcurrentExecutions = true)]
	private async Task Save()
	{
		if (!IsLoaded)
			return;
		if (saving)
		{
			saveAgain = true;
			return;
		}
		await UserAction.Request(async () =>
		{
			do
			{
				saveAgain = false;
				Problem = null;
				await api.ChangeServerSettings(new ServerSettingsRequest(null, null, null, null, null, new LanguageSettings(ChatLanguage)), stop);
			}
			while (saveAgain);
		}, problem => Problem = problem, stop, busy => saving = busy);
	}

	partial void OnChatLanguageChanged(Language value)
	{
		foreach (var choice in ChatLanguages)
			choice.ChatLanguageChanged();
	}
}
