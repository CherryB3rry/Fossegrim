using System.Globalization;
using Fossegrim.Core;
using Fossegrim.Core.Bots;

namespace Fossegrim.Server.Chat;

/// <summary>The words of what the bots write in chat.</summary>
internal sealed class ChatTexts : IChatTexts
{
	public string Format(ChatNotice notice) => notice switch
	{
		ChatNotice.Added(var track, var position) => track.Duration is { } duration
			? $"Added: {track.Title} ({Format(duration)}), position {position}"
			: $"Added: {track.Title}, position {position}",
		ChatNotice.NowPlaying(var track, var requestedBy) => $"Now playing: {track.Title}, requested by {requestedBy}",
		ChatNotice.Refused(var reason) => Format(reason),
		ChatNotice.NotFound(var link, var reason) => $"Cannot play {link}: {reason}",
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

	/// <summary>The title, or the link while it is not known.</summary>
	private static string NameOf(QueueItem item) => item.Track?.Title ?? item.Link;

	/// <summary>3:45, or 1:02:03 from an hour on.</summary>
	private static string Format(TimeSpan duration) => duration.ToString(
		duration >= TimeSpan.FromHours(1) ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
}
