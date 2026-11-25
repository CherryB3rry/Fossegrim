using TSLib;
using TSLib.Full;
using TSLib.Full.Book;
using TSLib.Helper;
using TSLib.Scheduler;

namespace Fossegrim.TeamSpeak.Tests;

/// <summary>Another client on the same server that prepares it and sees what the bot does.</summary>
internal sealed class Observer : IAsyncDisposable
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	private readonly DedicatedTaskScheduler scheduler = new(Id.Null);
	private readonly TsFullClient client;

	private Observer() => client = new TsFullClient(scheduler);

	public static async Task<Observer> Connect(string server)
	{
		var observer = new Observer();
		var data = new ConnectionDataFull(server, IdentityData.GenerateNewIdentity(), username: "Observer");
		var result = await observer.scheduler.InvokeAsync(() => observer.client.Connect(data)).WaitAsync(Patience);
		Assert.True(result.Ok);
		return observer;
	}

	/// <summary>Creates a channel that exists as long as someone is in it, and stays in it.</summary>
	public async Task CreateChannel(string name, string? password = null)
	{
		var result = await scheduler.InvokeAsync(() =>
			client.ChannelCreate(name, password: password, type: ChannelType.Temporary)).WaitAsync(Patience);
		Assert.True(result.Ok);
	}

	/// <summary>The name of the channel a client is in, or <c>null</c> when it is not on the server.</summary>
	public Task<string?> ChannelOf(string nickname) => scheduler.Invoke(() =>
		client.Book.Clients.Values.SingleOrDefault(c => c.Name == nickname) is { } found
			? client.Book.Channels[found.Channel].Name
			: null);

	/// <summary>Waits until a client is in a channel, or not on the server for <c>null</c>.</summary>
	public async Task Sees(string nickname, string? channel)
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		patience.CancelAfter(Patience);
		string? actual;
		while ((actual = await ChannelOf(nickname)) != channel && !patience.IsCancellationRequested)
			await Task.Delay(50, CancellationToken.None);
		Assert.Equal(channel, actual);
	}

	public async ValueTask DisposeAsync()
	{
		await scheduler.InvokeAsync(() => client.Disconnect())
			.WaitAsync(Patience)
			.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		client.Dispose();
		scheduler.Dispose();
	}
}
