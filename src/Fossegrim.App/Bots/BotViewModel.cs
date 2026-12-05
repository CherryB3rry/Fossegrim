using CommunityToolkit.Mvvm.ComponentModel;
using Fossegrim.App.Texts;
using Fossegrim.Contracts;

namespace Fossegrim.App.Bots;

/// <summary>
/// One bot as the server last told. Each part of its state carries the version it had then; what is older than that is
/// ignored, so that a loaded state and the events around it can arrive in any order. While the server cannot be
/// reached, what it told last is shown as unknown.
/// </summary>
internal sealed partial class BotViewModel(Guid id) : ObservableObject
{
	private long connectionVersion = long.MinValue;

	public Guid Id { get; } = id;

	public required PlaybackViewModel Playback { get; init; }

	[ObservableProperty]
	public partial string Nickname { get; private set; } = "";

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(StateText), nameof(CanConnect), nameof(CanDisconnect))]
	public partial ConnectionState State { get; private set; }

	/// <summary>
	/// Whether the state shown is the one the bot has now: from the last load on, until the connection to the server is
	/// gone.
	/// </summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(StateText), nameof(CanConnect), nameof(CanDisconnect))]
	public partial bool IsKnown { get; private set; }

	/// <summary>Why the bot is in its state, when that is not obvious.</summary>
	[ObservableProperty]
	public partial string? Reason { get; private set; }

	/// <summary>Why the bot is not in the channel of its settings.</summary>
	[ObservableProperty]
	public partial string? ChannelProblem { get; private set; }

	public string StateText => !IsKnown ? AppTexts.BotStateUnknown : State switch
	{
		ConnectionState.Stopped => AppTexts.BotStopped,
		ConnectionState.Connecting => AppTexts.BotConnecting,
		ConnectionState.Connected => AppTexts.BotConnected,
		ConnectionState.Backoff => AppTexts.BotBackoff,
		_ => AppTexts.BotFailed,
	};

	/// <summary>Whether the bot is not on its server and does not try to get there on its own right now.</summary>
	public bool CanConnect =>
		IsKnown && State is ConnectionState.Stopped or ConnectionState.Failed or ConnectionState.Backoff;

	/// <summary>Whether the bot is on its server or on its way there.</summary>
	public bool CanDisconnect =>
		IsKnown && State is ConnectionState.Connecting or ConnectionState.Connected or ConnectionState.Backoff;

	/// <summary>
	/// Forgets the versions, before the bot is joined again and its state loaded again: a server that has restarted
	/// counts its versions anew.
	/// </summary>
	public void ForgetVersions()
	{
		connectionVersion = long.MinValue;
		Playback.ForgetVersions();
	}

	/// <summary>The state as just loaded, which is the one the bot has now.</summary>
	public void Apply(BotState state)
	{
		ApplyConnection(state.Version, state.Nickname, state.Connection);
		Playback.Apply(state);
		IsKnown = true;
	}

	/// <summary>The server cannot be reached: what it told last may no longer be so, until it is loaded again.</summary>
	public void Forget()
	{
		IsKnown = false;
		Playback.Forget();
	}

	public void Apply(BotStateChanged change) => ApplyConnection(change.Version, change.Nickname, change.Connection);

	private void ApplyConnection(long version, string nickname, BotConnection connection)
	{
		if (version <= connectionVersion)
			return;
		connectionVersion = version;
		Nickname = nickname;
		State = connection.State;
		Reason = connection.Reason;
		ChannelProblem = connection.ChannelProblem;
	}

	public override string ToString() => $"{Nickname} ({Id}): {State} {Reason}";
}
