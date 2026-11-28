using System.Collections.ObjectModel;
using Fossegrim.App.Texts;
using Fossegrim.Contracts;

namespace Fossegrim.App.Bots;

/// <summary>The notifications of the server, each shown for a moment. Lives on the UI thread.</summary>
internal sealed class NotificationList(TimeProvider time, IUiThread ui) : IDisposable
{
	/// <summary>How long a notification is shown: long enough to read two lines.</summary>
	public static readonly TimeSpan ShownFor = TimeSpan.FromSeconds(6);

	private readonly HashSet<ITimer> hiding = [];

	/// <summary>What is shown now, oldest first.</summary>
	public ObservableCollection<string> Shown { get; } = [];

	/// <param name="bot">The nickname of the bot it is about; <c>null</c> for the whole server.</param>
	public void Show(Notification notification, string? bot)
	{
		var text = TextOf(notification, bot);
		Shown.Add(text);
		ITimer? timer = null;
		timer = time.CreateTimer(_ => ui.Post(() =>
		{
			if (!hiding.Remove(timer!))
				return;
			timer!.Dispose();
			Shown.Remove(text);
		}), null, ShownFor, Timeout.InfiniteTimeSpan);
		hiding.Add(timer);
	}

	public void Dispose()
	{
		foreach (var timer in hiding)
			timer.Dispose();
		hiding.Clear();
	}

	/// <summary>
	/// In the language of the app. The text of the server is in English and only used for kinds the app does not know.
	/// A server that does not name the track and the reason yet gets a text without them.
	/// </summary>
	private static string TextOf(Notification notification, string? bot) => notification switch
	{
		{ Kind: NotificationKind.YtDlpTooOld } => AppTexts.NotificationYtDlpTooOld,
		{ Kind: NotificationKind.TrackSkipped, Track: { } track, Reason: { } reason } =>
			string.Format(AppTexts.Culture, AppTexts.NotificationTrackSkippedBecause, bot, track, ReasonText(reason, notification.SourceSays)),
		{ Kind: NotificationKind.TrackSkipped } => string.Format(AppTexts.Culture, AppTexts.NotificationTrackSkipped, bot),
		{ Kind: NotificationKind.NotFound, Track: { } link, Reason: { } reason } =>
			string.Format(AppTexts.Culture, AppTexts.NotificationNotFoundBecause, bot, link, ReasonText(reason, notification.SourceSays)),
		{ Kind: NotificationKind.NotFound } => string.Format(AppTexts.Culture, AppTexts.NotificationNotFound, bot),
		_ => notification.Text,
	};

	/// <param name="sourceSays">What the source said; shown as it said it, since the app has no words for it.</param>
	private static string ReasonText(PlaybackProblem reason, string? sourceSays) => reason switch
	{
		PlaybackProblem.NothingFound => AppTexts.PlaybackProblemNothingFound,
		PlaybackProblem.Unavailable => sourceSays ?? AppTexts.PlaybackProblemUnavailable,
		PlaybackProblem.NotPlayable => AppTexts.PlaybackProblemNotPlayable,
		PlaybackProblem.ToolTooOld => AppTexts.PlaybackProblemToolTooOld,
		PlaybackProblem.ToolFailed => AppTexts.PlaybackProblemToolFailed,
		PlaybackProblem.NoAudio => AppTexts.PlaybackProblemNoAudio,
		PlaybackProblem.StreamBroke => AppTexts.PlaybackProblemStreamBroke,
		_ => AppTexts.PlaybackProblemUnexpected,
	};
}
