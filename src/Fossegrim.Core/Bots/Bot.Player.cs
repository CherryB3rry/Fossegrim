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

	// When the position was published last, as a timestamp of the clock.
	private long? positionPublishedAt;

	// Whether someone stopped the player. Then nothing starts by itself until someone plays or adds something.
	private bool held;

	public async Task<Result<PlayerView>> Play() => (await Ask(new BotMessage.Play())).Then(player => player);

	public async Task<Result<PlayerView>> Pause() => (await Ask(new BotMessage.Pause())).Then(player => player);

	public async Task<Result<PlayerView>> StopPlayer() => (await Ask(new BotMessage.Stop())).Then(player => player);

	public async Task<Result<QueueItem>> Remove(Guid item) => (await Ask(new BotMessage.Remove(item))).Then(removed => removed);

	public async Task<Result<PlayerView>> SetVolume(int volume) =>
		(await Ask(new BotMessage.SetVolume(volume))).Then(player => player);

	public async Task<Result<PlayerView>> Skip(Guid current) => (await Ask(new BotMessage.Skip(current))).Then(player => player);

	/// <summary>Resumes what is paused, or starts the queue.</summary>
	private Result<PlayerView> HandlePlay()
	{
		held = false;
		switch (state.Player.State)
		{
		case PlayerState.Paused:
			Audio.Paused = false;
			Change(state with { Player = state.Player with { State = PlayerState.Playing } });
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
		Audio.Paused = true;
		Change(state with { Player = state.Player with { State = PlayerState.Paused } });
		return state.Player;
	}

	private Result<PlayerView> HandleStop()
	{
		held = true;
		if (state.Player.State != PlayerState.Idle)
			GoIdle();
		return state.Player;
	}

	private Result<QueueItem> HandleRemove(Guid id)
	{
		if (state.Player.Current is { } current && current.Id == id)
		{
			HandleSkip(id);
			return current;
		}
		if (state.Queue.Find(item => item.Id == id) is not { } removed)
			return Refusal.ItemNotFound;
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
	private Result<PlayerView> HandleSkip(Guid current)
	{
		if (state.Player.Current?.Id != current)
			return Refusal.NotCurrent;
		held = false;
		PlayNext();
		return state.Player;
	}

	private void OnStreamOpened(Guid id, IAudioSource source)
	{
		if (state.Player is not { State: PlayerState.Starting, Current.Id: var current } || current != id)
		{
			source.Dispose();
			return;
		}
		playing = source;
		playingFrom = TimeSpan.Zero;
		Audio.Play(source);
	}

	private void OnStreamFailed(Guid id, string reason)
	{
		if (state.Player is not { State: PlayerState.Starting, Current: { } current } || current.Id != id)
			return;
		errors.PlaybackFailed(Id, current.Link, reason);
		PlayNext();
	}

	private void Handle(PlaybackEvent change)
	{
		if (change.Source != playing || state.Player.Current is not { Track: { } track } current)
			return;
		switch (change)
		{
		case PlaybackEvent.Started when state.Player.State == PlayerState.Starting:
			Change(state with { Player = state.Player with { State = PlayerState.Playing } });
			Tell(ChatTarget.Channel.Instance, new ChatNotice.NowPlaying(track, current.RequestedBy.Name));
			Describe(track.Title);
			break;

		case PlaybackEvent.Progressed(_, var played) when state.Player.State == PlayerState.Playing:
			if (positionPublishedAt is { } published && time.GetElapsedTime(published) < PositionInterval)
				break;
			positionPublishedAt = time.GetTimestamp();
			Change(state with { Player = state.Player with { Position = playingFrom + played } });
			break;

		case PlaybackEvent.Ended(_, var reason):
			playing = null;
			if (reason == TrackEndReason.Error)
				errors.PlaybackFailed(Id, current.Link, "The stream broke off.");
			PlayNext();
			break;
		}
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
			Change(state with { Queue = state.Queue.RemoveAt(0), Player = state.Player with { State = PlayerState.Starting, Current = next } });
			_ = OpenAsync(next);
			return;
		}
		if (state.Player.State != PlayerState.Idle)
			GoIdle();
	}

	/// <summary>Drops the current item.</summary>
	private void GoIdle()
	{
		StopAudio();
		Change(state with { Player = state.Player.Idle });
		Describe("");
	}

	private void StopAudio()
	{
		playing = null;
		Audio.Stop();
	}

	/// <summary>Gets a fresh stream for the item and opens its audio.</summary>
	private async Task OpenAsync(QueueItem item)
	{
		await LeaveTheLoop(Task.CompletedTask);
		IAudioSource? opened = null;
		BotMessage result;
		try
		{
			var track = item.Track!;
			var source = media.Of(track) ?? throw new MediaException("The source of this track is gone.");
			var stream = await source.GetStreamAsync(track, stopping.Token);
			opened = await audioSources.OpenAsync(stream, TimeSpan.Zero, stopping.Token);
			result = new BotMessage.StreamOpened(item.Id, opened);
		}
		catch (OperationCanceledException) when (stopping.IsCancellationRequested)
		{
			return;
		}
		catch (Exception e)
		{
			result = new BotMessage.StreamFailed(item.Id, ReasonOf(e));
		}
		if (!await Post(result))
			opened?.Dispose();
	}
}
