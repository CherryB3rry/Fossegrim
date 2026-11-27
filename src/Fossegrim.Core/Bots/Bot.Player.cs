using System.Collections.Immutable;
using Fossegrim.Core.Media;

namespace Fossegrim.Core.Bots;

/// <summary>
/// The player of the bot: which item plays and whether it plays. Every change of its state starts here, from a command or
/// from an event of the playback, the media or the connection.
/// </summary>
internal sealed partial class Bot
{
	/// <summary>"At most about once per second", with room for the playback to report a little early.</summary>
	private static readonly TimeSpan PositionInterval = TimeSpan.FromMilliseconds(900);

	// What was given to the playback last; null when nothing plays.
	private IAudioSource? playing;

	// Where in its track the source that plays began.
	private TimeSpan playingFrom;

	// The start of the current item that is under way; null when none is.
	private TrackStart? starting;

	// Whether the current item was started again after its stream broke off. It is not tried a third time.
	private bool retried;

	// Whether the channel was told that the current item plays. Not again when it goes on after a break.
	private bool announced;

	// When the position was published last, as a timestamp of the clock.
	private long? positionPublishedAt;

	// Whether the current item goes on where it is paused once the bot is connected: it was paused because the connection
	// was lost, or someone resumed it while the bot was not connected.
	private bool resumeOnConnect;

	// The last played tracks, newest first. Written by the loop only; everyone may read the current list.
	private volatile ImmutableList<HistoryEntry> history;

	// The last played track that was given to be stored. The next one waits for it.
	private Task storingHistory = Task.CompletedTask;

	// Whether someone stopped the player. Then nothing starts by itself until someone plays or adds something.
	private bool held;

	/// <summary>The last played tracks, newest first.</summary>
	public IReadOnlyList<HistoryEntry> History => history;

	public async Task<Result<PlayerView>> Play() => (await Ask(new BotMessage.Play())).Then(player => player);

	public async Task<Result<PlayerView>> Pause() => (await Ask(new BotMessage.Pause())).Then(player => player);

	public async Task<Result<PlayerView>> StopPlayer() => (await Ask(new BotMessage.Stop())).Then(player => player);

	/// <param name="onlyOf">The requester whose items alone may be removed; <c>null</c> for anyone's.</param>
	public async Task<Result<QueueItem>> Remove(Guid item, string? onlyOf) =>
		(await Ask(new BotMessage.Remove(item, onlyOf))).Then(removed => removed);

	public async Task<Result<PlayerView>> SetVolume(int volume) =>
		(await Ask(new BotMessage.SetVolume(volume))).Then(player => player);

	/// <param name="onlyOf">The requester whose items alone may be skipped; <c>null</c> for anyone's.</param>
	public async Task<Result<PlayerView>> Skip(Guid current, string? onlyOf) =>
		(await Ask(new BotMessage.Skip(current, onlyOf))).Then(player => player);

	/// <summary>Resumes what is paused, or starts the queue.</summary>
	private Result<PlayerView> HandlePlay()
	{
		held = false;
		switch (state.Player.State)
		{
		case PlayerState.Paused when playing is not null:
			Audio.Paused = false;
			Change(state with { Player = state.Player with { State = PlayerState.Playing } });
			break;

		case PlayerState.Paused when state.Connection.State == ConnectionState.Connected:
			// Its stream is gone; a fresh one goes on where it was paused.
			Start(state.Player.Current!, state.Player.Position);
			break;

		case PlayerState.Paused:
			resumeOnConnect = true;
			break;

		case PlayerState.Idle when state.Queue.IsEmpty:
			return Refusal.QueueEmpty;

		case PlayerState.Idle:
			PlayNext();
			break;
		}
		return state.Player;
	}

	private Result<PlayerView> HandlePause()
	{
		if (state.Player.State == PlayerState.Idle)
			return Refusal.NothingPlaying;
		resumeOnConnect = false;
		Hold();
		return state.Player;
	}

	private Result<PlayerView> HandleStop()
	{
		held = true;
		if (state.Player.State != PlayerState.Idle)
			GoIdle();
		return state.Player;
	}

	private Result<QueueItem> HandleRemove(Guid id, string? onlyOf)
	{
		if (state.Player.Current is { } current && current.Id == id)
			return HandleSkip(id, onlyOf).Then<QueueItem>(_ => current);
		if (state.Queue.Find(item => item.Id == id) is not { } removed)
			return Refusal.ItemNotFound;
		if (!IsOf(removed, onlyOf))
			return Refusal.NotOwnItem;
		// Whatever it is resolved to later is dropped.
		origins.Remove(id);
		Change(state with { Queue = state.Queue.Remove(removed) });
		return removed;
	}

	private Result<PlayerView> HandleVolume(int volume)
	{
		if (volume is < 0 or > PlayerView.MaxVolume)
			return Refusal.InvalidVolume;
		Audio.Volume = volume;
		Change(state with { Player = state.Player with { Volume = volume } });
		return state.Player;
	}

	/// <summary>Also when paused: the next item plays.</summary>
	private Result<PlayerView> HandleSkip(Guid current, string? onlyOf)
	{
		if (state.Player.Current is not { } playing || playing.Id != current)
			return Refusal.NotCurrent;
		if (!IsOf(playing, onlyOf))
			return Refusal.NotOwnItem;
		held = false;
		PlayNext();
		return state.Player;
	}

	/// <param name="requester">The ID of a requester; <c>null</c> for anyone.</param>
	private static bool IsOf(QueueItem item, string? requester) => requester is null || item.RequestedBy.Id == requester;

	private void OnStreamOpened(TrackStart start, IAudioSource source)
	{
		if (start != starting)
		{
			source.Dispose();
			return;
		}
		starting = null;
		playing = source;
		playingFrom = start.From;
		Audio.Play(source);
	}

	private void OnStreamFailed(TrackStart start, MediaFailure failure)
	{
		if (start != starting)
			return;
		starting = null;
		SkipBroken(start.Item, failure);
	}

	private void Handle(PlaybackEvent change)
	{
		if (change.Source != playing || state.Player.Current is not { Track: { } track } current)
			return;
		switch (change)
		{
		case PlaybackEvent.Started:
			// It may have been paused right before its first audio was sent.
			if (state.Player.State == PlayerState.Starting)
				Change(state with { Player = state.Player with { State = PlayerState.Playing } });
			if (!announced)
			{
				announced = true;
				Announce(new ChatNotice.NowPlaying(track, current.RequestedBy.Name));
				Remember(new HistoryEntry(track.Title, track.Link, current.RequestedBy.Name, time.GetUtcNow()));
			}
			// Also after a new connection, which starts without a description.
			Describe(track.Title);
			break;

		case PlaybackEvent.Progressed(_, var played) when state.Player.State == PlayerState.Playing:
			if (positionPublishedAt is { } published && time.GetElapsedTime(published) < PositionInterval)
				break;
			positionPublishedAt = time.GetTimestamp();
			Change(state with { Player = state.Player with { Position = playingFrom + played } });
			break;

		case PlaybackEvent.Ended(_, TrackEndReason.Error) when !retried:
			// Often only the stream address has expired; a fresh one goes on where it broke off.
			playing = null;
			retried = true;
			Start(current, state.Player.Position);
			break;

		case PlaybackEvent.Ended(_, TrackEndReason.Error):
			playing = null;
			SkipBroken(current, new MediaFailure(MediaProblem.StreamBroke, "The stream broke off."));
			break;

		case PlaybackEvent.Ended:
			playing = null;
			PlayNext();
			break;
		}
	}

	private void Remember(HistoryEntry entry)
	{
		var all = history.Insert(0, entry);
		history = all.Count > HistoryEntry.MaxEntries ? all.RemoveRange(HistoryEntry.MaxEntries, all.Count - HistoryEntry.MaxEntries) : all;
		storingHistory = StoreHistoryAsync(storingHistory, entry);
	}

	private async Task StoreHistoryAsync(Task previous, HistoryEntry entry)
	{
		await previous;
		await Task.Run(() => storage.AddToHistory(entry));
	}

	/// <summary>Tells everyone why the item was skipped, and plays the next one.</summary>
	private void SkipBroken(QueueItem item, MediaFailure failure)
	{
		errors.PlaybackFailed(Id, item.Link, failure.Detail);
		if (item.Track is { } track)
			Tell(ChatTarget.Channel.Instance, new ChatNotice.TrackFailed(track, failure));
		events.Publish(new BotEvent.TrackSkipped(Id, state.Version, item, failure.Detail));
		PlayNext();
	}

	/// <summary>The current item goes on where it was, or the queue starts.</summary>
	private void OnConnected()
	{
		if (state.Player.State == PlayerState.Paused && resumeOnConnect)
		{
			resumeOnConnect = false;
			Start(state.Player.Current!, state.Player.Position);
		}
		else
			StartIfIdle();
	}

	/// <summary>Nothing plays while the bot is not connected; what played goes on after it connected again.</summary>
	private void OnDisconnected()
	{
		if (state.Player.State is PlayerState.Starting or PlayerState.Playing)
		{
			resumeOnConnect = true;
			Hold();
		}
		// A stream that waits for long expires; a fresh one is taken when it goes on.
		if (playing is not null)
			StopAudio();
	}

	/// <summary>Pauses the current item where it is.</summary>
	private void Hold()
	{
		CancelStart();
		if (playing is not null)
			Audio.Paused = true;
		Change(state with { Player = state.Player with { State = PlayerState.Paused } });
	}

	/// <summary>Starts the queue, unless someone stopped the player.</summary>
	private void StartIfIdle()
	{
		if (state.Player.State == PlayerState.Idle && !held)
			PlayNext();
	}

	/// <summary>Starts the first item of the queue, if it can start; otherwise nothing plays.</summary>
	private void PlayNext()
	{
		if (state.Connection.State == ConnectionState.Connected && state.Queue.FirstOrDefault() is { IsResolved: true } next)
		{
			if (playing is not null)
				StopAudio();
			retried = false;
			announced = false;
			Change(state with { Queue = state.Queue.RemoveAt(0) });
			Start(next, TimeSpan.Zero);
			return;
		}
		if (state.Player.State != PlayerState.Idle)
			GoIdle();
	}

	/// <summary>Gets a fresh stream for the item and plays it from there once it is open.</summary>
	private void Start(QueueItem item, TimeSpan from)
	{
		CancelStart();
		starting = new TrackStart(item, from);
		positionPublishedAt = null;
		Change(state with { Player = state.Player with { State = PlayerState.Starting, Current = item, Position = from } });
		_ = OpenAsync(starting);
	}

	/// <summary>Stops getting a stream for the current item, if that is under way.</summary>
	private void CancelStart()
	{
		starting?.Cancel();
		starting = null;
	}

	/// <summary>Drops the current item.</summary>
	private void GoIdle()
	{
		CancelStart();
		StopAudio();
		Change(state with { Player = state.Player.ToIdle() });
		Describe("");
	}

	private void StopAudio()
	{
		playing = null;
		Audio.Stop();
	}

	/// <summary>Gets a fresh stream for the item and opens its audio. Whatever runs for it is ended when the start is given up.</summary>
	private async Task OpenAsync(TrackStart start)
	{
		await LeaveTheLoop(Task.CompletedTask);
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(start.Cancelled, stopping.Token);
		IAudioSource? opened = null;
		BotMessage result;
		try
		{
			var track = start.Item.Track!;
			var source = media.Of(track) ?? throw new MediaException(MediaProblem.NotPlayable, "The source of this track is gone.");
			var stream = await source.GetStreamAsync(track, cancellation.Token);
			opened = await audioSources.OpenAsync(stream, start.From, cancellation.Token);
			result = new BotMessage.StreamOpened(start, opened);
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
		{
			return;
		}
		catch (Exception e)
		{
			result = new BotMessage.StreamFailed(start, MediaFailure.Of(e));
		}
		if (!await Post(result))
			opened?.Dispose();
	}
}
