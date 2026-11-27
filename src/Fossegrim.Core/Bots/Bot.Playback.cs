using System.Collections.Immutable;
using Fossegrim.Core.Media;

namespace Fossegrim.Core.Bots;

/// <summary>The queue and the player of the bot. Audio never passes through here; the bot only says what plays.</summary>
internal sealed partial class Bot
{
	private static readonly TimeSpan ChatTimeout = TimeSpan.FromSeconds(5);

	// Where to answer the requests that came by chat, for the items that are still being resolved.
	private readonly Dictionary<Guid, ChatOrigin> origins = [];

	// What was given to the playback last; null when nothing plays.
	private IAudioSource? playing;

	// Whether the items that were being resolved when the server stopped are being resolved again.
	private bool resolvingStoredItems;

	// The last chat message or description that was started. The next one waits for it, so that they arrive in order.
	private Task chatWork = Task.CompletedTask;

	// What was last given to be stored of the queue, and the storing of it. The next one waits for it.
	private (QueueItem? Current, ImmutableList<QueueItem> Queue) storedQueue;
	private Task storingQueue = Task.CompletedTask;

	private IAudioPlayback Audio => voice.Audio;

	public async Task<Result<Guid>> Enqueue(string query, Requester by, ChatOrigin? origin) =>
		(await Ask(new BotMessage.Enqueue(query, by, origin))).Then(enqueued => enqueued);

	/// <summary>Called by the loop when it starts, also after a crash.</summary>
	private void StartPlayback()
	{
		if (!resolvingStoredItems)
		{
			resolvingStoredItems = true;
			foreach (var item in state.Queue.Where(item => !item.IsResolved))
				Resolve(item);
		}
		// After a crash, nobody knows how far the current item got; it plays again from its start.
		if (state.Player.Current is { } current)
		{
			StopAudio();
			Change(state with { Queue = state.Queue.Insert(0, current), Player = PlayerView.Idle });
		}
	}

	/// <summary>Called by the loop when it ends. The current item stays first in the stored queue.</summary>
	private async Task StopPlaybackAsync()
	{
		StopAudio();
		await chatWork;
		await storingQueue;
	}

	private void Handle(BotMessage.Enqueue command)
	{
		var (query, by, origin) = command;
		if (media.Find(query) is not Result<SourceOfQuery>.Ok({ Query: var link }))
		{
			Tell(origin?.Private, new ChatNotice.Refused(Refusal.LinkNotAllowed));
			command.Reply.SetResult(Refusal.LinkNotAllowed);
			return;
		}
		var item = new QueueItem(Guid.NewGuid(), link, new RequestedBy(by.Id, by.Name), null);
		if (origin is not null)
			origins[item.Id] = origin;
		Change(state with { Queue = state.Queue.Add(item) });
		Resolve(item);
		command.Reply.SetResult(item.Id);
	}

	/// <summary>One track takes the place of its item. The tracks of a playlist do so each with its own link.</summary>
	private void OnResolved(Guid id, IReadOnlyList<TrackInfo> tracks, int limit)
	{
		var index = state.Queue.FindIndex(item => item.Id == id);
		if (index < 0)
			return;
		var requested = state.Queue[index];
		var resolved = tracks.Count == 1
			? [requested with { Track = tracks[0] }]
			: tracks.Take(limit)
				.Select((track, number) => requested with { Id = number == 0 ? id : Guid.NewGuid(), Link = track.Link, Track = track })
				.ToList();
		Change(state with { Queue = state.Queue.RemoveAt(index).InsertRange(index, resolved) });
		if (origins.Remove(id, out var origin))
			Tell(origin.Answer, resolved.Count == 1
				? new ChatNotice.Added(resolved[0].Track!, index + 1)
				: new ChatNotice.PlaylistAdded(resolved.Count, limit));
		StartIfIdle();
	}

	private void OnNotResolved(Guid id, string reason)
	{
		if (state.Queue.Find(item => item.Id == id) is not { } item)
			return;
		Change(state with { Queue = state.Queue.Remove(item) });
		if (origins.Remove(id, out var origin))
			Tell(origin.Private, new ChatNotice.NotFound(item.Link, reason));
		// The item may have kept the items behind it from starting.
		StartIfIdle();
	}

	private void OnStreamOpened(Guid id, IAudioSource source)
	{
		if (state.Player is not { State: PlayerState.Starting, Current.Id: var current } || current != id)
		{
			source.Dispose();
			return;
		}
		playing = source;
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

		case PlaybackEvent.Ended(_, var reason):
			playing = null;
			if (reason == TrackEndReason.Error)
				errors.PlaybackFailed(Id, current.Link, "The stream broke off.");
			PlayNext();
			break;
		}
	}

	private void StartIfIdle()
	{
		if (state.Player.State == PlayerState.Idle)
			PlayNext();
	}

	/// <summary>Starts the first item of the queue, if it can start; otherwise nothing plays.</summary>
	private void PlayNext()
	{
		if (state.Connection.State == ConnectionState.Connected && state.Queue.FirstOrDefault() is { IsResolved: true } next)
		{
			Change(state with { Queue = state.Queue.RemoveAt(0), Player = new PlayerView(PlayerState.Starting, next) });
			_ = OpenAsync(next);
			return;
		}
		if (state.Player.State == PlayerState.Idle)
			return;
		StopAudio();
		Change(state with { Player = PlayerView.Idle });
		Describe("");
	}

	private void StopAudio()
	{
		playing = null;
		Audio.Stop();
	}

	private void Resolve(QueueItem item) => _ = ResolveAsync(item);

	private async Task ResolveAsync(QueueItem item)
	{
		await LeaveTheLoop(Task.CompletedTask);
		BotMessage result;
		try
		{
			if (media.Find(item.Link) is not Result<SourceOfQuery>.Ok((var source, var query, var isSearch)))
				throw new MediaException("This link cannot be played any more.");
			// Of a search, only the first result is used.
			var limit = isSearch ? 1 : settings.Load().PlaylistLimit;
			var tracks = await source.ResolveAsync(query, limit, stopping.Token);
			result = tracks.Count > 0
				? new BotMessage.Resolved(item.Id, tracks, limit)
				: new BotMessage.NotResolved(item.Id, "Nothing was found.");
		}
		catch (OperationCanceledException) when (stopping.IsCancellationRequested)
		{
			return;
		}
		catch (Exception e)
		{
			result = new BotMessage.NotResolved(item.Id, ReasonOf(e));
		}
		await Post(result);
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

	private static string ReasonOf(Exception e) =>
		e is MediaException ? e.Message : $"Unexpected error ({e.GetType().Name}).";

	/// <param name="target"><c>null</c> to tell nobody.</param>
	private void Tell(ChatTarget? target, ChatNotice notice)
	{
		if (target is not null)
			chatWork = SendAsync(chatWork, texts.Format(notice), (text, cancellation) => voice.SendChatAsync(target, text, cancellation));
	}

	private void Describe(string text) =>
		chatWork = SendAsync(chatWork, text, voice.SetDescriptionAsync);

	private async Task SendAsync(Task previous, string text, Func<string, CancellationToken, Task> send)
	{
		await LeaveTheLoop(previous);
		using var timeout = new CancellationTokenSource(ChatTimeout, time);
		try
		{
			await send(text, timeout.Token);
		}
		catch (Exception)
		{
			// The voice connection reports what it could not send; nothing more depends on it.
		}
	}

	private void StoreQueue()
	{
		var current = (state.Player.Current, state.Queue);
		if (current == storedQueue)
			return;
		storedQueue = current;
		var items = current.Current is null ? current.Queue : current.Queue.Insert(0, current.Current);
		storingQueue = StoreQueueAsync(storingQueue, items);
	}

	private async Task StoreQueueAsync(Task previous, IReadOnlyList<QueueItem> items)
	{
		await previous;
		await Task.Run(() => storage.SaveQueue(items));
	}
}
