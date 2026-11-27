using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Connection;
using Fossegrim.App.Texts;

namespace Fossegrim.App.Pairing;

/// <summary>
/// Pairs this device with a server: by the pasted pairing link, or by typed address and code after the user compared
/// the start of the certificate fingerprint with the printed link.
/// </summary>
internal sealed partial class PairingViewModel(Pairer pairer, Func<PairedServer, Task> paired) : ObservableObject
{
	[ObservableProperty]
	public partial string Link { get; set; } = "";

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(CheckedServer), nameof(FingerprintToCompare), nameof(IsLocalServer))]
	public partial string Address { get; set; } = "";

	[ObservableProperty]
	public partial string Code { get; set; } = "";

	/// <summary>The server at <see cref="Address"/> with the certificate it presented when checked; <c>null</c> until then.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(FingerprintToCompare), nameof(IsLocalServer))]
	public partial ServerEndpoint? CheckedServer { get; private set; }

	/// <summary>The start of the fingerprint the checked server presented, to compare with the printed link.</summary>
	public string? FingerprintToCompare => CheckedServer?.Pin?.FirstCharacters;

	/// <summary>Whether the checked server is on this machine, which uses no certificate.</summary>
	public bool IsLocalServer => CheckedServer is { Pin: null };

	[ObservableProperty]
	public partial PairingProblem? Problem { get; private set; }

	[ObservableProperty]
	public partial string? ProblemText { get; private set; }

	[ObservableProperty]
	public partial bool IsBusy { get; private set; }

	[RelayCommand]
	private async Task PairWithLink()
	{
		if (!PairingLink.TryParse(Link, out var link))
		{
			Show(new PairingException(PairingProblem.InvalidLink));
			return;
		}
		await Pair(link.Server, link.Code);
	}

	[RelayCommand]
	private async Task CheckAddress()
	{
		CheckedServer = null;
		if (!ServerEndpoint.TryParseAddress(Address, out var host, out var port))
		{
			Show(new PairingException(PairingProblem.InvalidAddress));
			return;
		}
		await Busy(async () => CheckedServer = await pairer.Inspect(host, port, CancellationToken.None));
	}

	/// <summary>Pairs with the checked server; the user has confirmed its fingerprint.</summary>
	[RelayCommand]
	private async Task PairWithCode()
	{
		if (CheckedServer is not { } server)
		{
			Show(new PairingException(PairingProblem.InvalidAddress));
			return;
		}
		await Pair(server, Code);
	}

	partial void OnAddressChanged(string value) => CheckedServer = null;

	private Task Pair(ServerEndpoint server, string code) => Busy(async () =>
	{
		var device = await pairer.Pair(server, code, CancellationToken.None);
		await paired(device);
	});

	private async Task Busy(Func<Task> work)
	{
		Problem = null;
		ProblemText = null;
		IsBusy = true;
		try
		{
			await work();
		}
		catch (PairingException e)
		{
			Show(e);
		}
		finally
		{
			IsBusy = false;
		}
	}

	private void Show(PairingException e)
	{
		Problem = e.Problem;
		ProblemText = e.Problem switch
		{
			PairingProblem.InvalidLink => AppTexts.PairingInvalidLink,
			PairingProblem.InvalidAddress => AppTexts.PairingInvalidAddress,
			PairingProblem.CertificateMismatch => AppTexts.PairingCertificateMismatch,
			PairingProblem.Unreachable => AppTexts.PairingUnreachable,
			PairingProblem.CodeRefused => AppTexts.PairingCodeRefused,
			PairingProblem.Paused => AppTexts.PairingPaused,
			PairingProblem.TokenNotStored => AppTexts.PairingTokenNotStored,
			_ => string.Format(AppTexts.Culture, AppTexts.PairingRejected, e.Detail),
		};
	}
}
