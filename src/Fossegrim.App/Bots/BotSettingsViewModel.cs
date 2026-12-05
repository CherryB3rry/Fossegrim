using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Connection;
using Fossegrim.App.Texts;
using Fossegrim.Contracts;

namespace Fossegrim.App.Bots;

/// <summary>
/// Every setting of one bot, for an Owner to change. Secrets cannot be read back: the page only tells whether one is set,
/// and takes a new one or its removal. Changes take effect on the next connect of the bot. Lives on the UI thread.
/// </summary>
internal sealed partial class BotSettingsViewModel(ServerApi api, Guid bot, Func<Task> close, CancellationToken stop)
	: ObservableObject
{
	/// <summary>The address the passwords belong to, as last loaded or saved.</summary>
	private string savedAddress = "";

	public Guid Bot { get; } = bot;

	[ObservableProperty]
	public partial bool IsLoaded { get; private set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(PasswordsGoWithTheAddress))]
	public partial string ServerAddress { get; set; } = "";

	[ObservableProperty]
	public partial string Nickname { get; set; } = "";

	/// <summary>Empty for the default channel of the TeamSpeak server.</summary>
	[ObservableProperty]
	public partial string Channel { get; set; } = "";

	/// <summary>Whether the bot connects when the server starts, if it was connected when the server stopped.</summary>
	[ObservableProperty]
	public partial bool ConnectOnStart { get; set; } = true;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ServerPasswordText), nameof(PasswordsGoWithTheAddress))]
	public partial SecretState ServerPasswordState { get; private set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ChannelPasswordText), nameof(PasswordsGoWithTheAddress))]
	public partial SecretState ChannelPasswordState { get; private set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IdentityText))]
	public partial SecretState IdentityState { get; private set; }

	public string ServerPasswordText => StateText(ServerPasswordState);

	public string ChannelPasswordText => StateText(ChannelPasswordState);

	public string IdentityText => StateText(IdentityState);

	/// <summary>A new server password; empty keeps the one there is.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(PasswordsGoWithTheAddress))]
	public partial string NewServerPassword { get; set; } = "";

	[ObservableProperty]
	public partial bool RemoveServerPassword { get; set; }

	/// <summary>A new channel password; empty keeps the one there is.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(PasswordsGoWithTheAddress))]
	public partial string NewChannelPassword { get; set; } = "";

	[ObservableProperty]
	public partial bool RemoveChannelPassword { get; set; }

	/// <summary>An identity to import in place of the one the bot has; empty keeps it.</summary>
	[ObservableProperty]
	public partial string NewIdentity { get; set; } = "";

	/// <summary>The offset TS3AudioBot stores next to its key; empty for other identities.</summary>
	[ObservableProperty]
	public partial string KeyOffset { get; set; } = "";

	/// <summary>
	/// Whether saving would remove a password: the server forgets both when the address changes, unless they are given again.
	/// </summary>
	public bool PasswordsGoWithTheAddress =>
		IsLoaded && ServerAddress.Trim() != savedAddress
		&& ((ServerPasswordState == SecretState.Set && NewServerPassword.Length == 0)
			|| (ChannelPasswordState == SecretState.Set && NewChannelPassword.Length == 0));

	[ObservableProperty]
	public partial string? Problem { get; private set; }

	[ObservableProperty]
	public partial bool IsBusy { get; private set; }

	public Task LoadAsync() => Busy(async () =>
	{
		Apply(await api.Settings(Bot, stop));
		IsLoaded = true;
		OnPropertyChanged(nameof(PasswordsGoWithTheAddress));
	});

	[RelayCommand]
	private Task Close() => close();

	/// <summary>Saves the settings, then imports the identity, if there is one to import.</summary>
	[RelayCommand]
	private async Task Save()
	{
		Problem = null;
		ulong offset = 0;
		if ((BotSettingsRules.Problem(ServerAddress, Nickname)
			?? (NewIdentity.Trim().Length > 0 ? BotSettingsRules.IdentityProblem(NewIdentity, KeyOffset, out offset) : null)) is { } problem)
		{
			Problem = problem;
			return;
		}
		await Busy(async () =>
		{
			var request = new BotSettingsRequest(
				ServerAddress.Trim(),
				Nickname.Trim(),
				Channel.Trim(),
				PasswordChange(NewServerPassword, RemoveServerPassword),
				PasswordChange(NewChannelPassword, RemoveChannelPassword),
				ConnectOnStart);
			Apply(await api.ChangeSettings(Bot, request, stop));
			NewServerPassword = "";
			NewChannelPassword = "";
			RemoveServerPassword = false;
			RemoveChannelPassword = false;
			if (NewIdentity.Trim().Length == 0)
				return;
			await api.ImportIdentity(Bot, new ImportIdentityRequest(NewIdentity.Trim(), offset), stop);
			NewIdentity = "";
			KeyOffset = "";
			IdentityState = SecretState.Set;
		});
	}

	/// <summary><c>null</c> keeps the password, empty removes it.</summary>
	private static string? PasswordChange(string password, bool remove) =>
		password.Length > 0 ? password : remove ? "" : null;

	private void Apply(BotSettings settings)
	{
		ServerAddress = savedAddress = settings.ServerAddress;
		Nickname = settings.Nickname;
		Channel = settings.Channel ?? "";
		ConnectOnStart = settings.ConnectOnStart;
		ServerPasswordState = settings.ServerPassword;
		ChannelPasswordState = settings.ChannelPassword;
		IdentityState = settings.Identity;
		OnPropertyChanged(nameof(PasswordsGoWithTheAddress));
	}

	private static string StateText(SecretState state) =>
		state == SecretState.Set ? AppTexts.SecretSet : AppTexts.SecretNotSet;

	private Task Busy(Func<Task> work) =>
		UserAction.Request(work, problem => Problem = problem, stop, busy => IsBusy = busy);
}
