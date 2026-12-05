using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Bots;
using Fossegrim.App.Connection;
using Fossegrim.App.Pairing;
using Fossegrim.App.Texts;

namespace Fossegrim.App.Desktop;

/// <summary>
/// The server that the app runs on this machine: whether it runs, and the buttons to stop and start it. While the app
/// shows its bots, whether it runs follows the connection to it, so that a server started or ended some other way is
/// shown as it is. Lives on the UI thread.
/// </summary>
/// <param name="paired">The server this device is paired with now, if any.</param>
/// <param name="pairWithAnotherServer">Shows the pairing for a server on another machine.</param>
/// <param name="stopsWithApp">Whether the server stops when the app closes, as the user set it last.</param>
/// <param name="keepStopsWithApp">Keeps that setting for the next start of the app; throws when it cannot.</param>
internal sealed partial class DesktopViewModel(
	LocalServer server, IAutostart autostart, Func<PairedServer?> paired, Func<Task> pairWithAnotherServer,
	bool stopsWithApp = false, Action<bool>? keepStopsWithApp = null)
	: ObservableObject
{
	private bool switchingBack;

	public LocalServer Server { get; } = server;

	/// <summary>
	/// Whether closing the app also stops the server, for those who want the bot gone with the app. Kept on this machine
	/// when set. Only an Owner can stop the server.
	/// </summary>
	[ObservableProperty]
	public partial bool StopsWithApp { get; set; } = stopsWithApp;

	partial void OnStopsWithAppChanged(bool value)
	{
		Problem = null;
		try
		{
			keepStopsWithApp?.Invoke(value);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			// It still applies until the app closes.
			Problem = AppTexts.DesktopStopWithAppNotKept;
		}
	}

	/// <summary>The app closes and the user wants the server stopped with it: stops it, if this device may.</summary>
	public Task StopWithApp() => CanStopServer ? StopServerCommand.ExecuteAsync(null) : Task.CompletedTask;

	/// <summary>Whether the operating system starts the server when this user logs in. Changes it when set.</summary>
	[ObservableProperty]
	public partial bool StartsAtLogin { get; set; } = autostart.IsOn;

	partial void OnStartsAtLoginChanged(bool value)
	{
		if (!switchingBack)
			_ = SwitchStartAtLogin(value);
	}

	private async Task SwitchStartAtLogin(bool on)
	{
		Problem = null;
		try
		{
			await Task.Run(() =>
			{
				if (on)
					autostart.TurnOn();
				else
					autostart.TurnOff();
			});
		}
		catch (AutostartException e)
		{
			Problem = string.Format(AppTexts.Culture, AppTexts.DesktopAutostartFailed, e.Message);
			switchingBack = true;
			StartsAtLogin = autostart.IsOn;
			switchingBack = false;
		}
	}

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(StateText), nameof(CanStopServer))]
	public partial bool IsRunning { get; private set; }

	/// <summary>Whether the server was stopped from here and has not run since.</summary>
	[ObservableProperty]
	public partial bool WasStopped { get; private set; }

	partial void OnIsRunningChanged(bool value)
	{
		if (value)
			WasStopped = false;
	}

	/// <summary>
	/// The connection of the bots page to this server changed. A server that answers runs; one that is lost no longer
	/// does, as far as the app knows, whether it was stopped, ended or crashed.
	/// </summary>
	public void Follow(LinkState link)
	{
		if (link == LinkState.Reconnecting)
			IsRunning = false;
		else if (link != LinkState.Connecting)
			IsRunning = true;
	}

	/// <summary>Whether this device is an Owner of the server, as the bots page knows it now.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(CanStopServer))]
	public partial bool IsOwner { get; set; }

	/// <summary>Only an Owner may stop the server, and only while it runs.</summary>
	public bool CanStopServer => IsRunning && IsOwner;

	public string StateText => IsRunning ? AppTexts.DesktopRunning : AppTexts.DesktopStopped;

	[ObservableProperty]
	public partial bool IsBusy { get; private set; }

	/// <summary>What went wrong last, for the user.</summary>
	[ObservableProperty]
	public partial string? Problem { get; private set; }

	/// <summary>
	/// The pairing link of the last start of the server. It is read once and deleted from the disk at once; it is kept
	/// only here, in case the token of this device is refused and the app has to pair again.
	/// </summary>
	private PairingLink? ownerLink;

	/// <summary>Starts the server unless it runs already, and takes the pairing link it wrote on its start.</summary>
	/// <param name="waitForLink">Whether to wait for the link also when the server runs already.</param>
	/// <exception cref="LocalServerException"/>
	public async Task EnsureRunning(bool waitForLink)
	{
		var started = await Server.EnsureRunning(CancellationToken.None);
		IsRunning = true;
		if (await Server.TakeOwnerLink(started || waitForLink, CancellationToken.None) is { } link)
			ownerLink = link;
	}

	/// <summary>The pairing link of the last start, which can be used once; <c>null</c> when there is none (any more).</summary>
	public PairingLink? TakeOwnerLink()
	{
		var link = ownerLink;
		ownerLink = null;
		return link;
	}

	[RelayCommand]
	private Task StartServer() => Busy(() => EnsureRunning(waitForLink: false));

	/// <summary>Ends the server; it does not come back until it is started again.</summary>
	[RelayCommand]
	private Task StopServer() => Busy(async () =>
	{
		if (!IsOwner || paired() is not { } device || !Server.Serves(device.Server))
			return;
		using var api = new ServerApi(device.Server, new CertificatePin(device.Server.Pin), device.Token);
		try
		{
			await api.Shutdown(CancellationToken.None);
		}
		catch (Exception e) when (e is HttpRequestException or TaskCanceledException or ServerProblemException)
		{
			throw new LocalServerException(e is ServerProblemException { Detail: { } detail }
				? string.Format(AppTexts.Culture, AppTexts.DesktopStopRefused, detail)
				: AppTexts.DesktopServerNotReachable, e);
		}
		await Server.WaitUntilStopped(CancellationToken.None);
		IsRunning = false;
		WasStopped = true;
	});

	/// <summary>For a bot on another machine. The server on this one keeps running until it is stopped.</summary>
	[RelayCommand]
	private Task PairWithAnotherServer() => pairWithAnotherServer();

	private Task Busy(Func<Task> work)
	{
		Problem = null;
		return UserAction.Run<LocalServerException>(work, e => Problem = e.Message, busy => IsBusy = busy);
	}
}
