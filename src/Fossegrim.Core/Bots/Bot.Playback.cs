using System.Collections.Immutable;
using Fossegrim.Core.Media;

namespace Fossegrim.Core.Bots;

/// <summary>The queue and the player of the bot. Audio never passes through here; the bot only says what plays.</summary>
internal sealed partial class Bot
{
	private static readonly TimeSpan ChatTimeout = TimeSpan.FromSeconds(5);

	// Where to answer the requests that came by chat, for the items that are still being resolved.
	private readonly Dictionary<Guid, ChatOrigin> origins = [];

	// Whether the loop ran before, and so has crashed when it starts again.
	private bool ranBefore;

	// The last chat message or description that was started. The next one waits for it, so that they arrive in order.
	private Task chatWork = Task.CompletedTask;

	// What was last given to be stored of the queue, and the storing of it. The next one waits for it, and then stores
	// what was given last, so that a slow disk is one write behind at most and not every change since.
	private (QueueItem? Current, ImmutableList<QueueItem> Queue) storedQueue;
	private volatile IReadOnlyList<QueueItem> queueToStore = [];
	private Task storingQueue = Task.CompletedTask;

	// What the storing wrote last. Only the storing uses it, one after the other.
	private IReadOnlyList<QueueItem>? writtenQueue;

	private IAudioPlayback Audio => voice.Audio;

	public async Task<Result<Guid>> Enqueue(string query, Requester by, ChatOrigin? origin) =>
		(await Ask(new BotMessage.Enqueue(query, by, origin))).Then(enqueued => enqueued);

	/// <summary>Writes in chat after what the bot is writing already; nothing when the bot has too much to do.</summary>
	public void Answer(ChatTarget target, ChatNotice notice) => mailbox.Writer.TryWrite(new BotMessage.Answer(target, notice));

	/// <summary>Called by the loop when it starts, also after a crash.</summary>
	private void StartPlayback()
	{
		Audio.Volume = state.Player.Volume;
		if (!ranBefore)
		{
			// The items that were being resolved when the server stopped are resolved again. The item that played then
			// waits where it was.
			ranBefore = true;
			foreach (var item in state.Queue.Where(item => !item.IsResolved))
				Resolve(item);
			return;
		}
		// After a crash, nobody knows how far the current item got; it plays again from its start.
		if (state.Player.Current is { } current)
		{
			CancelStart();
			StopAudio();
			Change(state with { Queue = state.Queue.Insert(0, current), Player = state.Player.ToIdle() });
		}
	}

	/// <summary>Called by the loop when it ends. The current item stays first in the stored queue.</summary>
	private async Task StopPlaybackAsync()
	{
		CancelStart();
		nextStream?.Cancel();
		nextStream = null;
		StopAudio();
		await chatWork;
		await storingQueue;
		await storingHistory;
	}

	private void Handle(BotMessage.Enqueue command)
	{
		var (query, by, origin) = command;
		if (media.Find(query) is not Result<SourceOfQuery>.Ok({ Query: var link }))
		{
			command.Reply.SetResult(Refusal.LinkNotAllowed);
			return;
		}
		var item = new QueueItem(Guid.NewGuid(), link, new RequestedBy(by.Id, by.Name), null);
		if (origin is not null)
			origins[item.Id] = origin;
		// Whoever adds something wants to hear it, also after a stop.
		held = false;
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

	private void OnNotResolved(Guid id, MediaFailure failure)
	{
		if (state.Queue.Find(item => item.Id == id) is not { } item)
			return;
		Change(state with { Queue = state.Queue.Remove(item) });
		if (origins.Remove(id, out var origin))
			Tell(origin.Private, new ChatNotice.NotFound(item.Link, failure));
		events.Publish(new BotEvent.NotResolved(Id, state.Version, item, failure));
		// The item may have kept the items behind it from starting.
		StartIfIdle();
	}

	private void Resolve(QueueItem item) => _ = ResolveAsync(item);

	private async Task ResolveAsync(QueueItem item)
	{
		await LeaveTheLoop(Task.CompletedTask);
		BotMessage result;
		try
		{
			if (media.Find(item.Link) is not Result<SourceOfQuery>.Ok((var source, var query, var isSearch)))
				throw new MediaException(MediaProblem.NotPlayable, "This link cannot be played any more.");
			// Of a search, only the first result is used.
			var limit = isSearch ? 1 : settings.Load().PlaylistLimit;
			var tracks = await source.ResolveAsync(query, limit, stopping.Token);
			result = tracks.Count > 0
				? new BotMessage.Resolved(item.Id, tracks, limit)
				: new BotMessage.NotResolved(item.Id, new MediaFailure(MediaProblem.NothingFound, "Nothing was found."));
		}
		catch (OperationCanceledException) when (stopping.IsCancellationRequested)
		{
			return;
		}
		catch (Exception e)
		{
			result = new BotMessage.NotResolved(item.Id, MediaFailure.Of(e));
		}
		await Post(result);
	}

	/// <summary>In the language the server settings have when it is written.</summary>
	/// <param name="target"><c>null</c> to tell nobody.</param>
	private void Tell(ChatTarget? target, ChatNotice notice)
	{
		if (target is not null)
			chatWork = SendAsync(chatWork, cancellation =>
				voice.SendChatAsync(target, texts.Format(notice, settings.Load().Language), cancellation));
	}

	/// <summary>Says in the channel what plays, unless an Owner turned that off.</summary>
	private void Announce(ChatNotice.NowPlaying notice) =>
		chatWork = SendAsync(chatWork, async cancellation =>
		{
			if (settings.Load() is { NowPlayingMessage: true, Language: var language })
				await voice.SendChatAsync(ChatTarget.Channel.Instance, texts.Format(notice, language), cancellation);
		});

	private void Describe(string text) =>
		chatWork = SendAsync(chatWork, cancellation => voice.SetDescriptionAsync(text, cancellation));

	/// <summary>Runs off the loop, after what was sent before.</summary>
	private async Task SendAsync(Task previous, Func<CancellationToken, Task> send)
	{
		await LeaveTheLoop(previous);
		using var timeout = new CancellationTokenSource(ChatTimeout, time);
		try
		{
			await send(timeout.Token);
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
		queueToStore = current.Current is null ? current.Queue : current.Queue.Insert(0, current.Current);
		storingQueue = StoreQueueAsync(storingQueue);
	}

	private async Task StoreQueueAsync(Task previous)
	{
		await previous;
		var items = queueToStore;
		// A storing before this one took it already.
		if (ReferenceEquals(items, writtenQueue))
			return;
		writtenQueue = items;
		await Task.Run(() => storage.SaveQueue(items));
	}
}
