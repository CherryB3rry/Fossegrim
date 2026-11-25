using System.Net;
using Fossegrim.Contracts;

namespace Fossegrim.Server.Tests;

/// <summary>What happens when a bot does not keep up. Its connection blocks it, which a real one never does.</summary>
public sealed class BotMailboxTests : ServerTest
{
	private const int Capacity = 1000;

	[Fact]
	public async Task FullMailboxAnswers503()
	{
		var server = StartServer();
		var bot = await BotClient.Create(await server.PairOwner(), new { serverAddress = "ts.example.net", nickname = "Music" });
		using var block = server.Voice.Connection.BlockConnect = new ManualResetEventSlim();
		var blocking = bot.Connect();
		(await server.Voice.Connection.NextAttempt()).Succeed();

		var requests = Enumerable.Range(0, Capacity + 1).Select(_ => bot.Connect()).ToList();
		using var refused = await await Task.WhenAny(requests);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
		Assert.Equal("application/problem+json", refused.Content.Headers.ContentType?.MediaType);
		// Reading is still possible, and the others are only waiting.
		Assert.Equal(ConnectionState.Connecting, (await bot.State()).Connection.State);

		block.Set();
		var responses = await Task.WhenAll(requests);
		Assert.Equal(Capacity, responses.Count(response => response.StatusCode == HttpStatusCode.Accepted));
		Assert.Equal(HttpStatusCode.Accepted, (await blocking).StatusCode);
		await bot.Reaches(ConnectionState.Connected);
	}

	[Fact]
	public async Task BotThatDoesNotAnswerInTimeAnswers503()
	{
		var server = StartServer();
		var bot = await BotClient.Create(await server.PairOwner(), new { serverAddress = "ts.example.net", nickname = "Music" });
		using var block = server.Voice.Connection.BlockConnect = new ManualResetEventSlim();
		var blocked = bot.Connect();
		(await server.Voice.Connection.NextAttempt()).Succeed();

		// The caller may start to wait a little after the bot has received the message.
		while (!blocked.IsCompleted)
		{
			Clock.Advance(TimeSpan.FromSeconds(5));
			await Task.Delay(5, TestContext.Current.CancellationToken);
		}

		using var response = await blocked;
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		block.Set();
	}
}
