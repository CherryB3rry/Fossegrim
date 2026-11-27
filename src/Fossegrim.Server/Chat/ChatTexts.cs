using System.Globalization;
using Fossegrim.Core;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Media;

namespace Fossegrim.Server.Chat;

/// <summary>The words of what the bots write in chat. Long answers are made to fit into one message.</summary>
internal sealed class ChatTexts : IChatTexts
{
	/// <summary>The most TeamSpeak takes in one chat message.</summary>
	public const int MaxLength = 1024;

	private const string Help = """
		Commands:
		!play <link or search> – add a YouTube link, a playlist or the first search result
		!queue – show the next items
		!np – show what is playing
		!skip – skip the current track
		!remove <number> – remove an item, numbered as in !queue
		!pause, !resume – pause and go on
		!stop – stop and keep the queue
		!volume <0-100> – set the volume
		!help – show this list
		""";

	public string Format(ChatNotice notice) => notice switch
	{
		ChatNotice.Added(var track, var position) => track.Duration is { } duration
			? $"Added: {track.Title} ({Format(duration)}), position {position}"
			: $"Added: {track.Title}, position {position}",
		ChatNotice.PlaylistAdded(var count, var limit) => $"{count} tracks added (max. {limit})",
		ChatNotice.NowPlaying(var track, var requestedBy) => $"Now playing: {track.Title}, requested by {requestedBy}",
		ChatNotice.Refused(var reason) => Format(reason),
		ChatNotice.NotFound(var link, var failure) => $"Cannot play {link}: {Format(failure)}",
		ChatNotice.TrackFailed(var track, var failure) => $"Skipped {track.Title}: {Format(failure)}",
		ChatNotice.Current(var player) => Format(player),
		ChatNotice.Queue queue => Format(queue),
		ChatNotice.Help => Help,
		ChatNotice.Paused => "Paused.",
		ChatNotice.Resumed => "Resumed.",
		ChatNotice.Stopped => "Stopped.",
		ChatNotice.VolumeSet(var volume) => $"Volume: {volume}.",
		ChatNotice.Removed(var item) => $"Removed: {NameOf(item)}.",
		ChatNotice.Skipped(var item) => $"Skipped: {NameOf(item)}.",
		_ => throw new ArgumentOutOfRangeException(nameof(notice), notice, null),
	};

	private static string Format(Refusal reason) => reason switch
	{
		Refusal.LinkNotAllowed => "Only YouTube links can be played.",
		Refusal.MailboxFull or Refusal.NoAnswer => "The bot is too busy. Try again later.",
		Refusal.Forbidden => "You are not allowed to do this.",
		Refusal.NothingPlaying => "Nothing is playing.",
		Refusal.QueueEmpty => "The queue is empty.",
		Refusal.ItemNotFound => "There is no such item in the queue. !queue shows the numbers.",
		Refusal.InvalidVolume => $"The volume goes from 0 to {PlayerView.MaxVolume}.",
		Refusal.NotCurrent => "That track is not playing any more.",
		_ => "This did not work.",
	};

	private static string Format(MediaFailure failure) => failure.Problem switch
	{
		MediaProblem.NothingFound => "Nothing was found.",
		MediaProblem.Unavailable => failure.Detail,
		MediaProblem.NotPlayable => "This cannot be played any more.",
		MediaProblem.ToolTooOld => "yt-dlp is too old for YouTube.",
		MediaProblem.ToolFailed => "yt-dlp or ffmpeg did not work.",
		MediaProblem.NoAudio => "The audio could not be read.",
		MediaProblem.StreamBroke => "The stream broke off.",
		_ => "Something unexpected went wrong.",
	};

	private static string Format(PlayerView player) => player switch
	{
		{ Current: null } => "Nothing is playing.",
		{ State: PlayerState.Paused, Current: var item } => $"Paused: {Line(item, int.MaxValue)}: {item.Track?.Link ?? item.Link}",
		{ Current: var item } => $"Now playing: {Line(item, int.MaxValue)}: {item.Track?.Link ?? item.Link}",
	};

	/// <summary>Titles are cut as far as it takes to fit.</summary>
	private static string Format(ChatNotice.Queue queue)
	{
		if (queue.Next.Count == 0)
			return "The queue is empty.";
		var text = Format(queue, int.MaxValue);
		if (text.Length <= MaxLength)
			return text;
		var room = (MaxLength - Format(queue, 0).Length) / queue.Next.Count;
		return Format(queue, room);
	}

	private static string Format(ChatNotice.Queue queue, int titleLength)
	{
		var more = queue.Total - queue.Next.Count;
		return string.Join('\n', [
			$"Queue ({queue.Total}):",
			.. queue.Next.Select((item, index) => $"{index + 1}. {Line(item, titleLength)}"),
			.. more > 0 ? [$"… and {more} more."] : Array.Empty<string>(),
		]);
	}

	/// <summary>Title, duration and requester.</summary>
	private static string Line(QueueItem item, int titleLength)
	{
		var name = Cut(NameOf(item), titleLength);
		return item.Track?.Duration is { } duration
			? $"{name} ({Format(duration)}), requested by {item.RequestedBy.Name}"
			: $"{name}, requested by {item.RequestedBy.Name}";
	}

	private static string Cut(string text, int length) =>
		text.Length <= length ? text : length <= 0 ? "" : text[..(length - 1)] + "…";

	/// <summary>The title, or the link while it is not known.</summary>
	private static string NameOf(QueueItem item) => item.Track?.Title ?? item.Link;

	/// <summary>3:45, or 1:02:03 from an hour on.</summary>
	private static string Format(TimeSpan duration) => duration.ToString(
		duration >= TimeSpan.FromHours(1) ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
}
