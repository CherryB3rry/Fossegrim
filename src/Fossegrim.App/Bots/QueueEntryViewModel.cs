using CommunityToolkit.Mvvm.Input;
using Fossegrim.Contracts;

namespace Fossegrim.App.Bots;

/// <summary>An item of the queue, or the current one, as the server last told.</summary>
internal sealed class QueueEntryViewModel(QueueItem item, Func<Guid, Task> remove)
{
	public Guid Id => item.Id;

	/// <summary>The title, or the link or search term while it is being resolved.</summary>
	public string Title => item.Title ?? item.Link;

	public bool IsResolving => item.State == QueueItemState.Resolving;

	/// <summary><c>null</c> while resolving, and for live streams.</summary>
	public TimeSpan? Duration => item.Duration;

	/// <summary>As <c>3:33</c>; empty when the duration is not known.</summary>
	public string DurationText => item.Duration is { } duration ? TimeText.Of(duration) : "";

	public string RequestedBy => item.RequestedBy;

	public IAsyncRelayCommand RemoveCommand { get; } = new AsyncRelayCommand(() => remove(item.Id));

	public override string ToString() => $"{Title} ({DurationText}) by {RequestedBy}, {item.State}";
}

/// <summary>How long something takes, as the chat of the bot writes it.</summary>
internal static class TimeText
{
	/// <summary><c>0:19</c>, <c>3:33</c> or <c>1:02:03</c>.</summary>
	public static string Of(TimeSpan time) => time.TotalHours >= 1
		? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
		: $"{time.Minutes}:{time.Seconds:00}";
}
