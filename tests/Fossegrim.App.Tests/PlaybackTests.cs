using System.Net.Http.Json;
using Fossegrim.App.Bots;
using Fossegrim.App.Texts;
using Fossegrim.Contracts;

namespace Fossegrim.App.Tests;

/// <summary>Operators put music into the queue of a bot and control its player from the app.</summary>
public sealed class PlaybackTests : AppTest
{
	private const string Zoo = "https://www.youtube.com/watch?v=jNQXAC9IVRw";
	private const string Next = "https://youtu.be/dQw4w9WgXcQ";
	private const string Third = "https://youtu.be/9bZkp7q19f0";

	[Fact]
	public async Task EnqueuedLinkShowsAsResolvingThenWithItsTitle()
	{
		var (server, app, bot) = await StartWithBot();
		await Playing(server, app, bot, Zoo, "Me at the zoo");
		var release = server.Media.Hold(Next, "Never Gonna Give You Up", TimeSpan.FromSeconds(213));

		await Enqueue(app, bot, Next);

		var resolving = await app.Shows(() => bot.Playback.Queue.SingleOrDefault(), item => item is not null);
		Assert.Equal((Next, true), app.Read(() => (resolving!.Title, resolving.IsResolving)));
		Assert.Equal("", app.Read(() => bot.Playback.Query));

		release.SetResult();

		var resolved = await app.Shows(() => bot.Playback.Queue.Single(), item => !item.IsResolving);
		Assert.Equal(("Never Gonna Give You Up", "3:33", "Test PC"),
			app.Read(() => (resolved.Title, resolved.DurationText, resolved.RequestedBy)));
	}

	[Fact]
	public async Task SearchTermIsEnqueuedLikeALink()
	{
		var (server, app, bot) = await StartWithBot();
		server.Media.AddSearch("zoo", Zoo, "Me at the zoo", TimeSpan.FromSeconds(19));

		await Enqueue(app, bot, "zoo");

		await app.Shows(() => bot.Playback.Current?.Title, title => title == "Me at the zoo");
	}

	[Fact]
	public async Task LinkThatIsNoYouTubeLinkShowsAProblem()
	{
		var (_, app, bot) = await StartWithBot();

		await Enqueue(app, bot, "https://example.com/song.mp3");

		Assert.Equal(AppTexts.PlaybackOnlyYouTube, app.Read(() => bot.Playback.Problem));
		Assert.Equal("https://example.com/song.mp3", app.Read(() => bot.Playback.Query));
	}

	[Fact]
	public async Task ItemIsRemovedFromTheQueue()
	{
		var (server, app, bot) = await StartWithBot();
		await Playing(server, app, bot, Zoo, "Me at the zoo");
		server.Media.Add(Next, "Never Gonna Give You Up", TimeSpan.FromSeconds(213));
		await Enqueue(app, bot, Next);
		var queued = await app.Shows(() => bot.Playback.Queue.SingleOrDefault(), item => item is { IsResolving: false });

		await app.Do(() => queued!.RemoveCommand.ExecuteAsync(null));

		await app.Shows(() => bot.Playback.Queue.Count, count => count == 0);
		Assert.Equal("Me at the zoo", app.Read(() => bot.Playback.Current?.Title));
	}

	[Fact]
	public async Task PlayerIsPausedAndResumed()
	{
		var (server, app, bot) = await StartWithBot();
		await Playing(server, app, bot, Zoo, "Me at the zoo");

		await app.Do(() => bot.Playback.PauseCommand.ExecuteAsync(null));

		await app.Shows(() => bot.Playback.State, state => state == PlayerState.Paused);
		Assert.True(server.Voice.Connection.FakeAudio.Paused);

		await app.Do(() => bot.Playback.PlayCommand.ExecuteAsync(null));

		await app.Shows(() => bot.Playback.State, state => state == PlayerState.Playing);
		Assert.False(server.Voice.Connection.FakeAudio.Paused);
		Assert.Null(app.Read(() => bot.Playback.Problem));
	}

	[Fact]
	public async Task SkipPlaysTheNextItem()
	{
		var (server, app, bot) = await StartWithBot();
		await Playing(server, app, bot, Zoo, "Me at the zoo");
		server.Media.Add(Next, "Never Gonna Give You Up", TimeSpan.FromSeconds(213));
		await Enqueue(app, bot, Next);
		await app.Shows(() => bot.Playback.Queue.SingleOrDefault()?.IsResolving, resolving => resolving == false);

		await app.Do(() => bot.Playback.SkipCommand.ExecuteAsync(null));

		await app.Shows(() => bot.Playback.Current?.Title, title => title == "Never Gonna Give You Up");
		Assert.Empty(app.Read(() => bot.Playback.Queue));
	}

	[Fact]
	public async Task StopEndsTheTrackUntilPlayIsPressed()
	{
		var (server, app, bot) = await StartWithBot();
		await Playing(server, app, bot, Zoo, "Me at the zoo");
		server.Media.Add(Next, "Never Gonna Give You Up", TimeSpan.FromSeconds(213));
		await Enqueue(app, bot, Next);
		await app.Shows(() => bot.Playback.Queue.SingleOrDefault()?.IsResolving, resolving => resolving == false);

		await app.Do(() => bot.Playback.StopCommand.ExecuteAsync(null));

		await app.Shows(() => (bot.Playback.State, bot.Playback.Current), shown => shown == (PlayerState.Idle, null));
		Assert.Single(app.Read(() => bot.Playback.Queue));

		await app.Do(() => bot.Playback.PlayCommand.ExecuteAsync(null));

		await app.Shows(() => bot.Playback.Current?.Title, title => title == "Never Gonna Give You Up");
	}

	[Fact]
	public async Task VolumeIsSetFromTheAppAndShownWhenSomeoneElseSetsIt()
	{
		var (server, app, bot) = await StartWithBot();
		Assert.Equal(50, app.Read(() => bot.Playback.Volume));

		app.Read(() => bot.Playback.Volume = 30);

		await app.Shows(() => server.Voice.Connection.FakeAudio.Volume, volume => volume == 30);

		using var other = server.ClientWith(Token);
		using var response = await other.PutAsJsonAsync($"/api/v1/bots/{bot.Id}/player/volume", new VolumeRequest(70),
			TestContext.Current.CancellationToken);
		response.EnsureSuccessStatusCode();

		await app.Shows(() => bot.Playback.Volume, volume => volume == 70);
		Assert.Equal(70, server.Voice.Connection.FakeAudio.Volume);
	}

	[Fact]
	public async Task ProgressMovesOnBetweenPositionEvents()
	{
		var (server, app, bot) = await StartWithBot();
		var audio = server.Voice.Connection.FakeAudio;
		await Playing(server, app, bot, Zoo, "Me at the zoo", TimeSpan.FromMinutes(3));
		Assert.Equal((TimeSpan.Zero, 0.0), app.Read(() => (bot.Playback.Position, bot.Playback.Progress)));

		Clock.Advance(TimeSpan.FromSeconds(2));

		await app.Shows(() => bot.Playback.Position, position => position == TimeSpan.FromSeconds(2));
		Assert.Equal(2.0 / 180, app.Read(() => bot.Playback.Progress), 6);
		Assert.Equal("0:02", app.Read(() => bot.Playback.PositionText));

		audio.Progress(TimeSpan.FromSeconds(10));

		await app.Shows(() => bot.Playback.Position, position => position == TimeSpan.FromSeconds(10));

		Clock.Advance(TimeSpan.FromSeconds(1.5));

		await app.Shows(() => bot.Playback.Position, position => position == TimeSpan.FromSeconds(11.5));

		Clock.Advance(TimeSpan.FromMinutes(10));

		await app.Shows(() => bot.Playback.Position, position => position == TimeSpan.FromMinutes(3));
		Assert.Equal(1.0, app.Read(() => bot.Playback.Progress));
	}

	[Fact]
	public async Task ProgressStandsStillWhilePaused()
	{
		var (server, app, bot) = await StartWithBot();
		await Playing(server, app, bot, Zoo, "Me at the zoo", TimeSpan.FromMinutes(3));
		server.Voice.Connection.FakeAudio.Progress(TimeSpan.FromSeconds(10));
		await app.Shows(() => bot.Playback.Position, position => position == TimeSpan.FromSeconds(10));

		await app.Do(() => bot.Playback.PauseCommand.ExecuteAsync(null));
		await app.Shows(() => bot.Playback.State, state => state == PlayerState.Paused);
		Clock.Advance(TimeSpan.FromSeconds(5));

		Assert.Equal(TimeSpan.FromSeconds(10), app.Read(() => bot.Playback.Position));
	}

	[Fact]
	public async Task ProgressStandsStillWhileTheServerCannotBeReached()
	{
		var server = await StartServer();
		await using var network = new TcpRelay(server.Address.Port);
		var (_, app, bot) = await StartWithBot(server, server.LinkTo(network.Port));
		await Playing(server, app, bot, Zoo, "Me at the zoo", TimeSpan.FromMinutes(3));
		server.Voice.Connection.FakeAudio.Progress(TimeSpan.FromSeconds(10));
		await app.Shows(() => bot.Playback.Position, position => position == TimeSpan.FromSeconds(10));

		network.Cut();
		await app.Shows(() => bot.Playback.IsKnown, known => !known);
		Clock.Advance(TimeSpan.FromSeconds(5));

		Assert.Equal(TimeSpan.FromSeconds(10), app.Read(() => bot.Playback.Position));
	}

	[Fact]
	public async Task ProgressKeepsMovingWhenOnlyTheVolumeChanges()
	{
		var (server, app, bot) = await StartWithBot();
		await Playing(server, app, bot, Zoo, "Me at the zoo", TimeSpan.FromMinutes(3));
		server.Voice.Connection.FakeAudio.Progress(TimeSpan.FromSeconds(10));
		await app.Shows(() => bot.Playback.Position, position => position == TimeSpan.FromSeconds(10));
		Clock.Advance(TimeSpan.FromSeconds(0.6));
		await app.Shows(() => bot.Playback.Position, position => position == TimeSpan.FromSeconds(10.6));

		app.Read(() => bot.Playback.Volume = 20);

		await app.Shows(() => server.Voice.Connection.FakeAudio.Volume, volume => volume == 20);
		Clock.Advance(TimeSpan.FromSeconds(0.2));
		await app.Shows(() => bot.Playback.Position, position => position == TimeSpan.FromSeconds(10.8));
	}

	[Fact]
	public async Task ItemIsMovedUpAndDownInTheQueue()
	{
		var (server, app, bot) = await StartWithBot();
		await Playing(server, app, bot, Zoo, "Me at the zoo");
		server.Media.Add(Next, "Never Gonna Give You Up", TimeSpan.FromSeconds(213));
		server.Media.Add(Third, "Gangnam Style", TimeSpan.FromSeconds(253));
		await Enqueue(app, bot, Next);
		await Enqueue(app, bot, Third);
		var queue = await app.Shows(() => bot.Playback.Queue, items => items.Count == 2 && items.All(item => !item.IsResolving));
		Assert.False(app.Read(() => queue[0].MoveUpCommand.CanExecute(null)));
		Assert.False(app.Read(() => queue[1].MoveDownCommand.CanExecute(null)));

		await app.Do(() => queue[1].MoveUpCommand.ExecuteAsync(null));

		await app.Shows(() => bot.Playback.Queue.Select(item => item.Title).ToList(),
			titles => titles is ["Gangnam Style", "Never Gonna Give You Up"]);
		await app.Do(() => app.Read(() => bot.Playback.Queue[0]).MoveDownCommand.ExecuteAsync(null));
		await app.Shows(() => bot.Playback.Queue.Select(item => item.Title).ToList(),
			titles => titles is ["Never Gonna Give You Up", "Gangnam Style"]);
		Assert.Null(app.Read(() => bot.Playback.Problem));
	}

	[Fact]
	public async Task TrackGoesOnWhereTheSliderIsLetGo()
	{
		var (server, app, bot) = await StartWithBot();
		await Playing(server, app, bot, Zoo, "Me at the zoo", TimeSpan.FromMinutes(3));
		await server.Media.NextOpened();
		Assert.True(app.Read(() => bot.Playback.CanSeek));

		app.Read(() =>
		{
			bot.Playback.BeginSeek();
			bot.Playback.PositionSeconds = 30;
			bot.Playback.PositionSeconds = 60;
			return 0;
		});
		// While it is held, the clock does not move it, and nothing is sent.
		Clock.Advance(TimeSpan.FromSeconds(1));
		Assert.Equal(("1:00", 0), app.Read(() => (bot.Playback.PositionText, server.Media.OpenedCount - 1)));

		app.Read(() =>
		{
			bot.Playback.EndSeek();
			return 0;
		});

		Assert.Equal(TimeSpan.FromSeconds(60), (await server.Media.NextOpened()).Start);
		await app.Shows(() => bot.Playback.State, state => state == PlayerState.Starting);
		Assert.Equal(TimeSpan.FromSeconds(60), app.Read(() => bot.Playback.Position));
	}

	[Fact]
	public async Task ClickOnTheSliderGoesThereAtOnce()
	{
		var (server, app, bot) = await StartWithBot();
		await Playing(server, app, bot, Zoo, "Me at the zoo", TimeSpan.FromMinutes(3));
		await server.Media.NextOpened();

		app.Read(() => bot.Playback.PositionSeconds = 90);

		Assert.Equal(TimeSpan.FromSeconds(90), (await server.Media.NextOpened()).Start);
		Assert.Null(app.Read(() => bot.Playback.Problem));
	}

	[Fact]
	public async Task NothingCanBeSoughtWhileNothingPlays()
	{
		var (_, app, bot) = await StartWithBot();

		Assert.False(app.Read(() => bot.Playback.CanSeek));
	}

	[Fact]
	public async Task NotificationIsShownBriefly()
	{
		var (_, app, bot) = await StartWithBot();

		await Enqueue(app, bot, Zoo);

		var shown = await app.Shows(() => app.BotList.Notifications.Shown.SingleOrDefault(), text => text is not null);
		Assert.Equal(string.Format(AppTexts.Culture, AppTexts.NotificationNotFoundBecause, "Music", Zoo,
			"This video is unavailable."), shown);
		Clock.Advance(TimeSpan.FromSeconds(5));
		Assert.Single(app.Read(() => app.BotList.Notifications.Shown));

		Clock.Advance(TimeSpan.FromSeconds(1));

		await app.Shows(() => app.BotList.Notifications.Shown.Count, count => count == 0);
	}

	[Fact]
	public async Task SkippedTrackIsNamedWithTheReason()
	{
		var (server, app, bot) = await StartWithBot();
		await Playing(server, app, bot, Zoo, "Me at the zoo");
		var audio = server.Voice.Connection.FakeAudio;
		// Once the stream is opened again; it breaks off again.
		audio.End(Core.Media.TrackEndReason.Error);
		await audio.NextPlayed();
		audio.Start();

		audio.End(Core.Media.TrackEndReason.Error);

		var shown = await app.Shows(() => app.BotList.Notifications.Shown.SingleOrDefault(), text => text is not null);
		Assert.Equal(string.Format(AppTexts.Culture, AppTexts.NotificationTrackSkippedBecause, "Music", "Me at the zoo",
			AppTexts.PlaybackProblemStreamBroke), shown);
	}

	/// <summary>Pairs the app with a new server that has one connected bot, and shows that bot.</summary>
	/// <param name="server">The server to use; <c>null</c> for a new one.</param>
	/// <param name="link">The link to pair with; <c>null</c> for the one of the server.</param>
	private async Task<(RunningServer Server, TestApp App, BotViewModel Bot)> StartWithBot(RunningServer? server = null,
		string? link = null)
	{
		server ??= await StartServer();
		await PairAndClose(link ?? server.Link);
		await server.CreateConnectedBot(Token);
		var app = await StartApp();
		var bot = await app.Shows(() => app.BotList.Bots.SingleOrDefault(), b => b?.State == ConnectionState.Connected);
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);
		return (server, app, bot!);
	}

	private static async Task Enqueue(TestApp app, BotViewModel bot, string query)
	{
		app.Read(() => bot.Playback.Query = query);
		await app.Do(() => bot.Playback.EnqueueCommand.ExecuteAsync(null));
	}

	/// <summary>Enqueues the link and waits until the app shows it playing.</summary>
	private static async Task Playing(RunningServer server, TestApp app, BotViewModel bot, string link, string title,
		TimeSpan? duration = null)
	{
		server.Media.Add(link, title, duration ?? TimeSpan.FromSeconds(19));
		await Enqueue(app, bot, link);
		await server.Voice.Connection.FakeAudio.NextPlayed();
		server.Voice.Connection.FakeAudio.Start();
		await app.Shows(() => (bot.Playback.State, bot.Playback.Current?.Title),
			shown => shown == (PlayerState.Playing, title));
	}
}
