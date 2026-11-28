using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Connection;
using Fossegrim.App.Pairing;
using Fossegrim.App.Texts;

namespace Fossegrim.App.Desktop;

/// <summary>
/// The server that the app runs on this machine: whether it runs, and the buttons to stop and start it. Lives on the
/// UI thread.
/// </summary>
/// <param name="paired">The server this device is paired with now, if any.</param>
/// <param name="pairWithAnotherServer">Shows the pairing for a server on another machine.</param>
internal sealed partial class DesktopViewModel(
	LocalServer server, IAutostart autostart, Func<PairedServer?> paired, Func<Task> pairWithAnotherServer)
	: ObservableObject
{
	private bool switchingBack;

	public LocalServer Server { get; } = server;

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

	/// <inheritdoc cref="LocalServer.EnsureRunning"/>
	public async Task EnsureRunning()
	{
		await Server.EnsureRunning(CancellationToken.None);
		IsRunning = true;
	}

	[RelayCommand]
	private Task StartServer() => Busy(async () =>
	{
		await EnsureRunning();
		// This device is paired already; the link of the new start is not needed.
		Server.ForgetOwnerLink();
	});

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
	});

	/// <summary>For a bot on another machine. The server on this one keeps running until it is stopped.</summary>
	[RelayCommand]
	private Task PairWithAnotherServer() => pairWithAnotherServer();

	private async Task Busy(Func<Task> work)
	{
		Problem = null;
		IsBusy = true;
		try
		{
			await work();
		}
		catch (LocalServerException e)
		{
			Problem = e.Message;
		}
		finally
		{
			IsBusy = false;
		}
	}
}
