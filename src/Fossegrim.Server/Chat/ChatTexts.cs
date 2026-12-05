using System.Collections;
using System.Globalization;
using System.Resources;
using Fossegrim.Core;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Media;
using Fossegrim.Core.Settings;

namespace Fossegrim.Server.Chat;

/// <summary>
/// The words of what the bots write in chat, from <c>Texts/English.resx</c> and <c>Texts/German.resx</c>.
/// Long answers are made to fit into one message.
/// </summary>
internal sealed class ChatTexts : IChatTexts
{
	/// <summary>The most TeamSpeak takes in one chat message.</summary>
	public const int MaxLength = 1024;

	/// <summary>
	/// Each language is a neutral resource of its own, so that no culture has to exist on the machine and both stay in the
	/// main assembly.
	/// </summary>
	private static readonly IReadOnlyDictionary<Language, ResourceManager> Resources = Enum.GetValues<Language>()
		.ToDictionary(language => language, language => new ResourceManager(
			$"{typeof(ChatTexts).Namespace}.Texts.{language}", typeof(ChatTexts).Assembly));

	/// <summary>The keys of the texts in a language.</summary>
	internal static IReadOnlySet<string> Keys(Language language) =>
		Resources[language].GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)!
			.Cast<DictionaryEntry>()
			.Select(entry => (string)entry.Key)
			.ToHashSet();

	public string Format(ChatNotice notice, Language language) => new Writer(Resources[language]).Format(notice);

	/// <summary>The texts of one language.</summary>
	private readonly struct Writer(ResourceManager texts)
	{
		public string Format(ChatNotice notice) => notice switch
		{
			ChatNotice.Added(var track, var position) => track.Duration is { } duration
				? Text("Added", track.Title, Duration(duration), position)
				: Text("AddedWithoutDuration", track.Title, position),
			ChatNotice.PlaylistAdded(var count, var limit) => Text("PlaylistAdded", count, limit),
			ChatNotice.NowPlaying(var track, var requestedBy) => Text("NowPlaying", track.Title, requestedBy),
			ChatNotice.Refused(var reason) => Format(reason),
			ChatNotice.NotFound(var link, var failure) => Text("NotFound", link, Format(failure)),
			ChatNotice.TrackFailed(var track, var failure) => Text("TrackFailed", track.Title, Format(failure)),
			ChatNotice.Current(var player) => Format(player),
			ChatNotice.Queue queue => Format(queue),
			ChatNotice.Help => Text("Help"),
			ChatNotice.PlayUsage => Text("PlayUsage"),
			ChatNotice.Paused => Text("Paused"),
			ChatNotice.Resumed => Text("Resumed"),
			ChatNotice.Stopped => Text("Stopped"),
			ChatNotice.VolumeSet(var volume) => Text("VolumeSet", volume),
			ChatNotice.Removed(var item) => Text("Removed", NameOf(item)),
			ChatNotice.Skipped(var item) => Text("Skipped", NameOf(item)),
			_ => throw new ArgumentOutOfRangeException(nameof(notice), notice, null),
		};

		/// <summary>
		/// The text <c>Refusal.&lt;name&gt;</c>; one text for both kinds of a busy bot, and <c>Refusal.Other</c> for refusals
		/// that only the app gets. Each may name the highest volume.
		/// </summary>
		private string Format(Refusal reason)
		{
			var name = reason is Refusal.MailboxFull or Refusal.NoAnswer ? "Busy" : reason.ToString();
			return Text(texts.GetString($"Refusal.{name}", CultureInfo.InvariantCulture) is null ? "Refusal.Other" : $"Refusal.{name}",
				PlayerView.MaxVolume);
		}

		/// <summary>The detail is English; only of <see cref="MediaProblem.Unavailable"/> it is shown, as the source's own words.</summary>
		private string Format(MediaFailure failure) => Text($"Problem.{failure.Problem}", failure.Detail);

		private string Format(PlayerView player) => player switch
		{
			{ Current: null } => Text("NothingPlaying"),
			{ State: PlayerState.Paused, Current: var item } => Text("PausedAt", Line(item, int.MaxValue), item.Track?.Link ?? item.Link),
			{ Current: var item } => Text("Playing", Line(item, int.MaxValue), item.Track?.Link ?? item.Link),
		};

		/// <summary>Titles are cut as far as it takes to fit.</summary>
		private string Format(ChatNotice.Queue queue)
		{
			if (queue.Next.Count == 0)
				return Text("QueueEmpty");
			var text = Format(queue, int.MaxValue);
			if (text.Length <= MaxLength)
				return text;
			var room = (MaxLength - Format(queue, 0).Length) / queue.Next.Count;
			return Format(queue, room);
		}

		private string Format(ChatNotice.Queue queue, int titleLength)
		{
			var more = queue.Total - queue.Next.Count;
			var writer = this;
			return string.Join('\n', [
				Text("QueueHeader", queue.Total),
				.. queue.Next.Select((item, index) => $"{index + 1}. {writer.Line(item, titleLength)}"),
				.. more > 0 ? [Text("QueueMore", more)] : Array.Empty<string>(),
			]);
		}

		/// <summary>Title, duration and requester.</summary>
		private string Line(QueueItem item, int titleLength)
		{
			var name = Cut(NameOf(item), titleLength);
			return item.Track?.Duration is { } duration
				? Text("Line", name, Duration(duration), item.RequestedBy.Name)
				: Text("LineWithoutDuration", name, item.RequestedBy.Name);
		}

		private string Text(string key, params object[] arguments)
		{
			var text = texts.GetString(key, CultureInfo.InvariantCulture)
				?? throw new InvalidOperationException($"The chat text {key} is missing.");
			return string.Format(CultureInfo.InvariantCulture, text, arguments);
		}
	}

	private static string Cut(string text, int length) =>
		text.Length <= length ? text : length <= 0 ? "" : text[..(length - 1)] + "…";

	/// <summary>The title, or the link while it is not known.</summary>
	private static string NameOf(QueueItem item) => item.Track?.Title ?? item.Link;

	/// <summary>
	/// An invisible character that keeps what is on both sides of it together. After a colon, it keeps the TeamSpeak
	/// client from reading the colon and the digit after it as an emoticon, such as <c>:0</c> in <c>3:05:56</c>.
	/// </summary>
	internal const char WordJoiner = '⁠';

	/// <summary>3:45, or 1:02:03 from an hour on, with a <see cref="WordJoiner"/> after each colon.</summary>
	private static string Duration(TimeSpan duration) => duration.ToString(
		duration >= TimeSpan.FromHours(1) ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture)
		.Replace(":", $":{WordJoiner}", StringComparison.Ordinal);
}
