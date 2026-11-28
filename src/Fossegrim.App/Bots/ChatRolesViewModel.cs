using System.Collections.ObjectModel;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Connection;
using Fossegrim.Contracts;

namespace Fossegrim.App.Bots;

/// <summary>
/// Who may control one bot in TeamSpeak chat, for an Owner to change. Every change is saved at once and takes effect
/// with the next chat message. Lives on the UI thread.
/// </summary>
internal sealed partial class ChatRolesViewModel(ServerApi api, Guid bot, Func<Task> close, CancellationToken stop)
	: ObservableObject
{
	private bool saving;
	private bool saveAgain;

	public Guid Bot { get; } = bot;

	[ObservableProperty]
	public partial bool IsLoaded { get; private set; }

	/// <summary>The answer to "who may control the bot in chat?"</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsEveryone), nameof(IsSelected), nameof(IsNobody))]
	public partial ChatControlMode Mode { get; set; }

	public bool IsEveryone
	{
		get => Mode == ChatControlMode.Everyone;
		set => Choose(ChatControlMode.Everyone, value);
	}

	public bool IsSelected
	{
		get => Mode == ChatControlMode.Selected;
		set => Choose(ChatControlMode.Selected, value);
	}

	public bool IsNobody
	{
		get => Mode == ChatControlMode.Nobody;
		set => Choose(ChatControlMode.Nobody, value);
	}

	/// <summary>Whether only users in the channel of the bot may control it.</summary>
	[ObservableProperty]
	public partial bool ChannelOnly { get; set; }

	/// <summary>Whether Listeners may add to the queue with <c>!play</c>.</summary>
	[ObservableProperty]
	public partial bool ListenersMayPlay { get; set; }

	/// <summary>
	/// The server groups to pick DJ groups from: those of the TeamSpeak server, and those chosen before that it no longer
	/// lists or that are unknown while the bot is not connected, by their ID.
	/// </summary>
	public ObservableCollection<DjGroupChoice> Groups { get; } = [];

	/// <summary>The users on the TeamSpeak server, to make DJs with one click.</summary>
	public ObservableCollection<OnlineUserViewModel> OnlineUsers { get; } = [];

	/// <summary>The DJ users, by nickname while they are online, else by unique ID.</summary>
	public ObservableCollection<DjUserViewModel> DjUsers { get; } = [];

	/// <summary>
	/// Whether the groups and users of the TeamSpeak server are unknown, because the bot is not connected to it.
	/// </summary>
	[ObservableProperty]
	public partial bool ServerListsUnknown { get; private set; }

	[ObservableProperty]
	public partial string? Problem { get; private set; }

	public Task LoadAsync() => Guarded(async () =>
	{
		var roles = await api.Roles(Bot, stop);
		Mode = roles.Mode;
		ChannelOnly = roles.ChannelOnly;
		ListenersMayPlay = roles.ListenersMayPlay;
		await LoadServerLists(roles.DjGroups ?? [], roles.DjUsers ?? []);
		IsLoaded = true;
	});

	/// <summary>Asks the TeamSpeak server again for its groups and users, after the bot has connected or someone came online.</summary>
	[RelayCommand]
	private Task Refresh() => Guarded(() => LoadServerLists(
		[.. Groups.Where(group => group.IsDj).Select(group => group.Id)], [.. DjUsers.Select(dj => dj.UniqueId)]));

	[RelayCommand]
	private Task MakeDj(OnlineUserViewModel user)
	{
		if (user.IsDj)
			return Task.CompletedTask;
		user.IsDj = true;
		DjUsers.Add(new DjUserViewModel(user.UniqueId, user.Nickname));
		return Save();
	}

	[RelayCommand]
	private Task RemoveDj(DjUserViewModel dj)
	{
		DjUsers.Remove(dj);
		foreach (var user in OnlineUsers.Where(user => user.UniqueId == dj.UniqueId))
			user.IsDj = false;
		return Save();
	}

	private async Task LoadServerLists(IReadOnlyList<string> djGroups, IReadOnlyList<string> djUsers)
	{
		IReadOnlyList<ServerGroup> groups = [];
		IReadOnlyList<OnlineUser> online = [];
		try
		{
			groups = await api.ServerGroups(Bot, stop);
			online = await api.OnlineUsers(Bot, stop);
			ServerListsUnknown = false;
		}
		catch (ServerProblemException e) when (e.Status == HttpStatusCode.Conflict)
		{
			ServerListsUnknown = true;
		}
		Groups.Clear();
		foreach (var group in groups)
			Groups.Add(new DjGroupChoice(group.Id, group.Name, djGroups.Contains(group.Id, StringComparer.Ordinal)));
		foreach (var id in djGroups.Where(id => groups.All(group => group.Id != id)))
			Groups.Add(new DjGroupChoice(id, id, isDj: true));
		OnlineUsers.Clear();
		foreach (var user in online)
			OnlineUsers.Add(new OnlineUserViewModel(user.UniqueId, user.Nickname) { IsDj = djUsers.Contains(user.UniqueId, StringComparer.Ordinal) });
		DjUsers.Clear();
		foreach (var id in djUsers)
			DjUsers.Add(new DjUserViewModel(id, online.FirstOrDefault(user => user.UniqueId == id)?.Nickname ?? id));
	}

	[RelayCommand]
	private Task Close() => close();

	/// <summary>
	/// Saves what the page shows. A change while the last one is still being saved is saved right after it, so that the
	/// server ends up with the last one.
	/// </summary>
	[RelayCommand(AllowConcurrentExecutions = true)]
	private async Task Save()
	{
		if (!IsLoaded)
			return;
		if (saving)
		{
			saveAgain = true;
			return;
		}
		saving = true;
		try
		{
			do
			{
				saveAgain = false;
				Problem = null;
				await api.ChangeRoles(Bot, Current(), stop);
			}
			while (saveAgain);
		}
		catch (OperationCanceledException) when (stop.IsCancellationRequested)
		{
		}
		catch (Exception e) when (e is HttpRequestException or ServerProblemException or TaskCanceledException)
		{
			Problem = BotListViewModel.ProblemText(e);
		}
		finally
		{
			saving = false;
		}
	}

	private ChatRoles Current() => new(Mode,
		[.. Groups.Where(group => group.IsDj).Select(group => group.Id)], [.. DjUsers.Select(dj => dj.UniqueId)],
		ChannelOnly, ListenersMayPlay);

	/// <summary>What goes wrong is shown, not thrown.</summary>
	private async Task Guarded(Func<Task> work)
	{
		Problem = null;
		try
		{
			await work();
		}
		catch (OperationCanceledException) when (stop.IsCancellationRequested)
		{
		}
		catch (Exception e) when (e is HttpRequestException or ServerProblemException or TaskCanceledException)
		{
			Problem = BotListViewModel.ProblemText(e);
		}
	}

	/// <summary>A radio button: only the one that is checked changes the answer.</summary>
	private void Choose(ChatControlMode mode, bool chosen)
	{
		if (chosen)
			Mode = mode;
	}
}

/// <summary>A server group that can be made a DJ group.</summary>
internal sealed partial class DjGroupChoice(string id, string name, bool isDj) : ObservableObject
{
	public string Id { get; } = id;

	public string Name { get; } = name;

	[ObservableProperty]
	public partial bool IsDj { get; set; } = isDj;
}

/// <summary>A user on the TeamSpeak server.</summary>
internal sealed partial class OnlineUserViewModel(string uniqueId, string nickname) : ObservableObject
{
	public string UniqueId { get; } = uniqueId;

	public string Nickname { get; } = nickname;

	[ObservableProperty]
	public partial bool IsDj { get; set; }
}

/// <summary>A DJ user. Stays a DJ by unique ID when the nickname changes.</summary>
internal sealed record DjUserViewModel(string UniqueId, string Name);
