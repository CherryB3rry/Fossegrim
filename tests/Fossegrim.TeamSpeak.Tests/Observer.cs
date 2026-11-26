using TSLib;
using TSLib.Commands;
using TSLib.Full;
using TSLib.Full.Book;
using TSLib.Helper;
using TSLib.Messages;
using TSLib.Scheduler;

namespace Fossegrim.TeamSpeak.Tests;

/// <summary>Another client on the same server that prepares it and sees what the bot does.</summary>
internal sealed class Observer : IAsyncDisposable
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	private readonly DedicatedTaskScheduler scheduler = new(Id.Null);
	private readonly TsFullClient client;

	private Observer() => client = new TsFullClient(scheduler);

	public static Task<Observer> Connect(string server) => Connect(server, IdentityData.GenerateNewIdentity(), "Observer");

	/// <summary>
	/// An observer in the server admin group. The first time on a server, it uses the privilege key from the environment
	/// variable <c>FOSSEGRIM_TS_TOKEN_&lt;port&gt;</c>, which the server prints to its log when it is created. Its identity
	/// is kept in the temporary folder for later runs, because a key can be used only once.
	/// </summary>
	public static async Task<Observer> ConnectAsAdmin(string server)
	{
		var port = server[(server.LastIndexOf(':') + 1)..];
		var file = Path.Combine(Path.GetTempPath(), $"fossegrim-ts-admin-{port}.txt");
		Observer admin;
		if (File.Exists(file) && IdentityData.FromTsIdentity(await File.ReadAllTextAsync(file)).GetOk(out var known))
			admin = await Connect(server, known, "Admin");
		else
		{
			var token = Environment.GetEnvironmentVariable($"FOSSEGRIM_TS_TOKEN_{port}");
			if (string.IsNullOrEmpty(token))
				Assert.Skip($"Set FOSSEGRIM_TS_TOKEN_{port} to the privilege key of the server.");
			var identity = IdentityData.GenerateNewIdentity();
			admin = await Connect(server, identity, "Admin");
			await admin.Do(client => client.PrivilegeKeyUse(token));
			await File.WriteAllTextAsync(file, identity.ToTsIdentity());
		}
		await admin.AllowConnectingOften();
		return admin;
	}

	/// <summary>
	/// Lets clients connect more often than a server usually allows, so that the tests are not refused. An address that
	/// is refused already stays refused for about ten minutes.
	/// </summary>
	private Task AllowConnectingOften() => Do(client => client.SendVoid(new TsCommand("serveredit")
	{
		{ "virtualserver_antiflood_points_needed_ip_block", 100_000 },
		{ "virtualserver_antiflood_points_needed_command_block", 100_000 },
		{ "virtualserver_antiflood_points_tick_reduce", 1000 },
	}));

	private static async Task<Observer> Connect(string server, IdentityData identity, string nickname)
	{
		var observer = new Observer();
		var data = new ConnectionDataFull(server, identity, username: nickname);
		var result = await observer.scheduler.InvokeAsync(() => observer.client.Connect(data)).WaitAsync(Patience);
		Assert.True(result.Ok);
		return observer;
	}

	/// <summary>The ID of the channel the observer is in, as a path for connection settings.</summary>
	public Task<string> OwnChannel() => scheduler.Invoke(() => ChannelPath.Of(client.Book.OwnChannel!.Id.Value));

	/// <summary>The ID of the channel a client is in, as a path for connection settings.</summary>
	public Task<string> ChannelIdOf(string nickname) => scheduler.Invoke(() =>
		ChannelPath.Of(client.Book.Clients.Values.Single(found => found.Name == nickname).Channel.Value));

	public Task KickFromChannel(string nickname) => Do(async client =>
		await client.KickClientFromChannel(await IdOf(nickname), "Out of here"));

	public Task KickFromServer(string nickname, string message) => Do(async client =>
		await client.KickClientFromServer(await IdOf(nickname), message));

	public Task Ban(string nickname, string reason) => Do(async client =>
		await client.BanClient((await IdOf(nickname)).Value, TimeSpan.FromMinutes(1), reason));

	public Task RemoveAllBans() => Do(client => client.SendVoid(new TsCommand("bandelall")));

	/// <param name="password"><c>null</c> removes the password.</param>
	public Task SetServerPassword(string? password) => Do(client => client.SendVoid(new TsCommand("serveredit")
	{
		// Clients send the password the way they send it when they connect.
		{ "virtualserver_password", password is null ? "" : Password.FromPlain(password).HashedPassword },
	}));

	public Task SetNeededSecurityLevel(int level) => Do(client => client.SendVoid(new TsCommand("serveredit")
	{
		{ "virtualserver_needed_identity_security_level", level },
	}));

	private Task<ClientId> IdOf(string nickname) =>
		scheduler.Invoke(() => client.Book.Clients.Values.Single(found => found.Name == nickname).Id);

	private async Task Do(Func<TsFullClient, Task<E<CommandError>>> command)
	{
		var result = await scheduler.InvokeAsync(() => command(client)).WaitAsync(Patience);
		Assert.True(result.Ok, result.Ok ? null : result.Error.ErrorFormat());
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
