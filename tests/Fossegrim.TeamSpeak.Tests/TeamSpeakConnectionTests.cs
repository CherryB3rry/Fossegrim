using Fossegrim.Core.Bots;
using Microsoft.Extensions.Logging.Abstractions;
using TSLib.Testing;

namespace Fossegrim.TeamSpeak.Tests;

/// <summary>The adapter against a fake server that behaves the way the real ones were seen to.</summary>
public sealed class TeamSpeakConnectionTests : IAsyncDisposable
{
	private static readonly Secret Identity = new TeamSpeakIdentities().Create();

	private readonly FakeTeamSpeakServer server = FakeTeamSpeakServer.Start();
	private readonly IVoiceConnection connection =
		new TeamSpeakConnectionFactory(NullLoggerFactory.Instance, TimeProvider.System).Create();

	public TeamSpeakConnectionTests() => server.Channels =
	[
		new(1, 0, "Default Channel", IsDefault: true),
		new(2, 0, "Music"),
	];

	/// <summary>TeamSpeak 6 puts a client as far along a path as its channels exist.</summary>
	[Fact]
	public async Task BotThatLandsPartWayAlongAMissingPathGoesToTheDefaultChannel()
	{
		server.EntryChannel = 2;

		Assert.Equal("The channel does not exist.", await Connect("Music/Missing"));

		Assert.Contains("cid=1", await server.Received("clientmove", TestContext.Current.CancellationToken));
	}

	/// <summary>TeamSpeak 3 puts a client into the default channel for a path that does not exist.</summary>
	[Fact]
	public async Task BotThatLandsInTheDefaultChannelForAMissingPathStaysThere()
	{
		server.EntryChannel = 1;

		Assert.Equal("The channel does not exist.", await Connect("Music/Missing"));

		Assert.DoesNotContain(server.Commands, command => command.StartsWith("clientmove ", StringComparison.Ordinal));
	}

	private async Task<string?> Connect(string channel)
	{
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(10));
		return await connection.ConnectAsync(
			new ConnectionSettings(server.Address, "Music", channel, Identity, null, null), timeout.Token);
	}

	public async ValueTask DisposeAsync()
	{
		await connection.DisconnectAsync(TestContext.Current.CancellationToken);
		await server.DisposeAsync();
	}
}
