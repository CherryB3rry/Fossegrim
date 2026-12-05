using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Connection;
using Fossegrim.App.Texts;
using Fossegrim.Contracts;

namespace Fossegrim.App.Bots;

/// <summary>
/// The queue and the player of one bot, as the server last told, and what the user asks of them. The queue and the player
/// each carry the version they had then, like the connection of the bot. Lives on the UI thread.
/// </summary>
/// <param name="time">The clock by which the position moves on between the positions the server tells.</param>
/// <param name="ui">Where the position is moved on.</param>
internal sealed partial class PlaybackViewModel(Guid bot, ServerApi api, TimeProvider time, IUiThread ui)
	: ObservableObject, IDisposable
{
	/// <summary>How often the position moves on while an item plays: often enough for a bar that moves smoothly.</summary>
	private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(200);

	private long queueVersion = long.MinValue;
	private long playerVersion = long.MinValue;

	// Whether the volume is being set from what the server told, and so is not sent back to it.
	private bool volumeFromServer;

	// Whether a volume is being sent; then the server's volume is not shown, so that the slider does not jump back.
	private bool sendingVolume;

	// The volume the user chose while another one was being sent.
	private int? volumeToSend;

	// The position the server told last, and when it arrived, as a timestamp of the clock.
	private TimeSpan toldPosition;
	private long toldAt;

	// Moves the position on while an item plays; null otherwise.
	private ITimer? ticking;

	/// <summary>The link or search term to add.</summary>
	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(EnqueueCommand))]
	public partial string Query { get; set; } = "";

	/// <summary>What plays after the current item, in this order.</summary>
	[ObservableProperty]
	public partial IReadOnlyList<QueueEntryViewModel> Queue { get; private set; } = [];

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsPlaying))]
	public partial PlayerState State { get; private set; }

	/// <summary>Whether pause is what the user can do, rather than play.</summary>
	public bool IsPlaying => State is PlayerState.Playing or PlayerState.Starting;

	/// <summary>From 0 to 100. What the user sets is sent to the server.</summary>
	[ObservableProperty]
	public partial int Volume { get; set; } = 50;

	/// <summary>The item that plays or is about to; <c>null</c> when nothing does.</summary>
	[ObservableProperty]
	public partial QueueEntryViewModel? Current { get; private set; }

	/// <summary>
	/// How far the current item got: the position the server told last, moved on by the time since while it plays, up
	/// to the end of the item.
	/// </summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(Progress), nameof(PositionText))]
	public partial TimeSpan Position { get; private set; }

	/// <summary>From 0 to 1; 0 when the duration is not known, as for live streams.</summary>
	public double Progress => Current?.Duration is { } duration && duration > TimeSpan.Zero
		? Math.Clamp(Position / duration, 0, 1)
		: 0;

	public string PositionText => TimeText.Of(Position);

	/// <summary>What went wrong with what the user last asked; <c>null</c> when it worked.</summary>
	[ObservableProperty]
	public partial string? Problem { get; private set; }

	/// <inheritdoc cref="BotViewModel.IsKnown"/>
	[ObservableProperty]
	public partial bool IsKnown { get; private set; }

	/// <inheritdoc cref="BotViewModel.ForgetVersions"/>
	public void ForgetVersions() => queueVersion = playerVersion = long.MinValue;

	/// <inheritdoc cref="BotViewModel.Apply(BotState)"/>
	public void Apply(BotState state)
	{
		ApplyQueue(state.Version, state.Queue);
		ApplyPlayer(state.Version, state.Player);
		IsKnown = true;
	}

	/// <summary>
	/// The server cannot be reached: the position no longer moves on, and nothing can be asked of the player until its
	/// state is loaded again.
	/// </summary>
	public void Forget()
	{
		IsKnown = false;
		StopTicking();
	}

	public void Apply(QueueChanged change) => ApplyQueue(change.Version, change.Queue);

	public void Apply(NowPlayingChanged change) => ApplyPlayer(change.Version, change.Player);

	public void Apply(PlayerPositionChanged change)
	{
		if (change.Version <= playerVersion || change.ItemId != Current?.Id)
			return;
		playerVersion = change.Version;
		Tell(change.Position);
	}

	public void Dispose() => StopTicking();

	private bool CanEnqueue => !string.IsNullOrWhiteSpace(Query);

	[RelayCommand(CanExecute = nameof(CanEnqueue))]
	private async Task Enqueue()
	{
		var query = Query.Trim();
		if (await Ask(token => api.Enqueue(bot, query, token), enqueueing: true))
			Query = "";
	}

	/// <summary>Plays the queue, or goes on where the current item was paused.</summary>
	[RelayCommand]
	private Task Play() => Ask(token => api.Play(bot, token), playing: true);

	[RelayCommand]
	private Task Pause() => Ask(token => api.Pause(bot, token));

	/// <summary>Ends the current item; nothing plays until play is pressed or something is added.</summary>
	[RelayCommand]
	private Task Stop() => Ask(token => api.Stop(bot, token));

	[RelayCommand]
	private Task Skip() => Current is { Id: var current }
		? Ask(token => api.Skip(bot, current, token))
		: Task.CompletedTask;

	private Task Remove(Guid item) => Ask(token => api.Remove(bot, item, token));

	partial void OnVolumeChanged(int value)
	{
		if (volumeFromServer)
			return;
		volumeToSend = value;
		if (!sendingVolume)
			_ = SendVolume();
	}

	/// <summary>Sends the volume the user chose last, one at a time, however fast the slider moves.</summary>
	private async Task SendVolume()
	{
		sendingVolume = true;
		try
		{
			while (volumeToSend is { } volume)
			{
				volumeToSend = null;
				await Ask(token => api.Volume(bot, volume, token));
			}
		}
		finally
		{
			sendingVolume = false;
		}
	}

	private void ApplyQueue(long version, IReadOnlyList<QueueItem> queue)
	{
		if (version <= queueVersion)
			return;
		queueVersion = version;
		Queue = [.. queue.Select(Entry)];
	}

	private void ApplyPlayer(long version, NowPlaying player)
	{
		if (version <= playerVersion)
			return;
		playerVersion = version;
		// A change of the volume alone tells the position that arrived already; the bar keeps moving from where it is.
		// A bar that stands still, also one that stopped while the server could not be reached, starts from the told one.
		var movedOn = ticking is null || player.State != State || player.Current?.Id != Current?.Id
			|| player.Position != toldPosition;
		State = player.State;
		Current = player.Current is { } current ? Entry(current) : null;
		if (movedOn)
			Tell(player.Position);
		if (State == PlayerState.Playing)
			ticking ??= time.CreateTimer(_ => ui.Post(MoveOn), null, Tick, Tick);
		else
			StopTicking();
		if (!sendingVolume)
		{
			volumeFromServer = true;
			Volume = player.Volume;
			volumeFromServer = false;
		}
	}

	private QueueEntryViewModel Entry(QueueItem item) => new(item, Remove);

	private void Tell(TimeSpan position)
	{
		toldPosition = position;
		toldAt = time.GetTimestamp();
		Position = position;
		OnPropertyChanged(nameof(Progress));
	}

	private void StopTicking()
	{
		ticking?.Dispose();
		ticking = null;
	}

	private void MoveOn()
	{
		if (ticking is null)
			return;
		var position = toldPosition + time.GetElapsedTime(toldAt);
		Position = Current?.Duration is { } duration && position > duration ? duration : position;
	}

	/// <summary>Sends what the user asked. What changes because of it arrives as events.</summary>
	/// <returns>Whether the server did it.</returns>
	private async Task<bool> Ask(Func<CancellationToken, Task> request, bool enqueueing = false, bool playing = false)
	{
		Problem = null;
		try
		{
			await request(CancellationToken.None);
			return true;
		}
		catch (ServerProblemException e)
		{
			Problem = e.Status switch
			{
				HttpStatusCode.BadRequest when enqueueing => AppTexts.PlaybackOnlyYouTube,
				HttpStatusCode.Conflict when playing => AppTexts.PlaybackQueueEmpty,
				// Someone else was faster: the track is already skipped, paused or stopped. The events show it.
				HttpStatusCode.Conflict => null,
				_ => string.Format(AppTexts.Culture, AppTexts.PlaybackRefused, e.Detail ?? ((int)e.Status).ToString()),
			};
		}
		catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
		{
			Problem = AppTexts.PlaybackNoAnswer;
		}
		catch (ObjectDisposedException)
		{
			// The app is closing.
		}
		return false;
	}
}
