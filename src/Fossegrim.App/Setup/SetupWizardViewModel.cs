using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Bots;
using Fossegrim.App.Connection;
using Fossegrim.App.Texts;
using Fossegrim.Contracts;

namespace Fossegrim.App.Setup;

/// <summary>
/// Sets up a new bot: checks the programs of the server, asks for the TeamSpeak server, nickname and channel, and for a
/// new or an imported identity, then creates the bot and connects it. Lives on the UI thread.
/// </summary>
/// <param name="finished">
/// Called once the wizard is done or cancelled, with the bot it created; <c>null</c> when it created none.
/// </param>
internal sealed partial class SetupWizardViewModel(ServerApi api, Func<Guid?, Task> finished, CancellationToken stop)
	: ObservableObject
{
	/// <summary>The bot that was created, though its identity could not be imported yet.</summary>
	private Guid? created;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsToolsStep), nameof(IsServerStep), nameof(IsIdentityStep), nameof(CanGoBack))]
	public partial SetupStep Step { get; private set; } = SetupStep.Tools;

	public bool IsToolsStep => Step == SetupStep.Tools;

	public bool IsServerStep => Step == SetupStep.Server;

	public bool IsIdentityStep => Step == SetupStep.Identity;

	public bool CanGoBack => Step > SetupStep.Tools;

	public ToolViewModel YtDlp { get; } = new("yt-dlp", YtDlpHint);

	public ToolViewModel Ffmpeg { get; } = new("ffmpeg", state => state is ToolState.Found or ToolState.Checking ? null : AppTexts.ToolFfmpegHint);

	public ToolViewModel Deno { get; } = new("Deno", state => state switch
	{
		ToolState.Missing => AppTexts.ToolDenoHint,
		ToolState.TooOld => AppTexts.ToolDenoTooOldHint,
		_ => null,
	});

	public IReadOnlyList<ToolViewModel> Tools => [YtDlp, Ffmpeg, Deno];

	/// <summary>Whether the server lacks a program it needs. The wizard goes on anyway.</summary>
	public bool ToolsMissing => Tools.Any(tool => tool.State is ToolState.Missing or ToolState.TooOld);

	[ObservableProperty]
	public partial string ServerAddress { get; set; } = "";

	[ObservableProperty]
	public partial string ServerPassword { get; set; } = "";

	[ObservableProperty]
	public partial string Nickname { get; set; } = "Fossegrim";

	[ObservableProperty]
	public partial string Channel { get; set; } = "";

	[ObservableProperty]
	public partial string ChannelPassword { get; set; } = "";

	/// <summary>Whether the bot gets an identity the user has; otherwise the server creates a new one.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(CreateNewIdentity))]
	public partial bool ImportIdentity { get; set; }

	/// <summary>The other choice than <see cref="ImportIdentity"/>.</summary>
	public bool CreateNewIdentity
	{
		get => !ImportIdentity;
		set => ImportIdentity = !value;
	}

	/// <summary>As the TeamSpeak client exports it, or a key as TS3AudioBot stores it.</summary>
	[ObservableProperty]
	public partial string Identity { get; set; } = "";

	/// <summary>The offset TS3AudioBot stores next to its key; empty for other identities.</summary>
	[ObservableProperty]
	public partial string KeyOffset { get; set; } = "";

	[ObservableProperty]
	public partial string? Problem { get; private set; }

	[ObservableProperty]
	public partial bool IsBusy { get; private set; }

	/// <summary>Shows the programs of the server. Should the server still be looking, it is asked to finish first.</summary>
	public Task StartAsync() => Busy(async () =>
	{
		var status = await api.Status(stop);
		Apply(status.Tools);
		if (Tools.Any(tool => tool.State == ToolState.Checking))
			Apply(await api.CheckTools(stop));
	});

	[RelayCommand]
	private Task CheckToolsAgain() => Busy(async () => Apply(await api.CheckTools(stop)));

	[RelayCommand]
	private Task Next()
	{
		Problem = null;
		if (Step == SetupStep.Tools)
			Step = SetupStep.Server;
		else if (Step == SetupStep.Server && Validated() is { } problem)
			Problem = problem;
		else if (Step == SetupStep.Server)
			Step = SetupStep.Identity;
		return Task.CompletedTask;
	}

	[RelayCommand]
	private void Back()
	{
		Problem = null;
		if (Step > SetupStep.Tools)
			Step--;
	}

	[RelayCommand]
	private Task Cancel() => finished(created);

	/// <summary>Creates the bot, gives it the identity to import, and connects it.</summary>
	[RelayCommand]
	private async Task Create()
	{
		ulong offset = 0;
		if (ImportIdentity && BotSettingsRules.IdentityProblem(Identity, KeyOffset, out offset) is { } problem)
		{
			Problem = problem;
			return;
		}
		var done = false;
		await Busy(async () =>
		{
			if (created is null)
			{
				try
				{
					created = (await api.CreateBot(Settings(), stop)).Id;
				}
				catch (ServerProblemException)
				{
					Step = SetupStep.Server;
					throw;
				}
			}
			if (ImportIdentity)
				await api.ImportIdentity(created.Value, new ImportIdentityRequest(Identity.Trim(), offset), stop);
			await api.Connect(created.Value, stop);
			done = true;
		});
		if (done)
			await finished(created);
	}

	private BotSettingsRequest Settings() => new(
		ServerAddress.Trim(),
		Nickname.Trim(),
		string.IsNullOrWhiteSpace(Channel) ? null : Channel.Trim(),
		ServerPassword.Length == 0 ? null : ServerPassword,
		ChannelPassword.Length == 0 ? null : ChannelPassword);


	/// <summary>What the server would refuse anyway, told before anything is sent.</summary>
	private string? Validated() => BotSettingsRules.Problem(ServerAddress, Nickname);

	private void Apply(ToolsStatus tools)
	{
		YtDlp.Apply(tools.YtDlp);
		Ffmpeg.Apply(tools.Ffmpeg);
		Deno.Apply(tools.Deno);
		OnPropertyChanged(nameof(ToolsMissing));
	}

	private async Task Busy(Func<Task> work)
	{
		Problem = null;
		IsBusy = true;
		try
		{
			await work();
		}
		catch (OperationCanceledException) when (stop.IsCancellationRequested)
		{
		}
		catch (Exception e) when (e is HttpRequestException or ServerProblemException or TaskCanceledException)
		{
			Problem = BotListViewModel.ProblemText(e);
		}
		finally
		{
			IsBusy = false;
		}
	}

	private static string? YtDlpHint(ToolState state) => state switch
	{
		ToolState.Missing => AppTexts.ToolYtDlpHint,
		ToolState.TooOld => AppTexts.ToolYtDlpTooOldHint,
		_ => null,
	};
}
