using Fossegrim.Core.Bots;

namespace Fossegrim.Server.Tests;

/// <summary>The language the bots write in chat, as the Owner chooses it.</summary>
public sealed class ChatLanguageTests : PlayerTest
{
	private static readonly ChatTarget Alice = new ChatTarget.User("7");

	[Fact]
	public async Task ChangedLanguageAppliesToTheNextMessage()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var bot = await BotClient.Create(server, owner, Settings);
		var connection = server.Voice.Connection;
		await ConnectSuccessfully(server, bot);

		await Language(owner, "de");
		connection.Say("!skip");
		Assert.Equal(new SentChat(Alice, "Gerade läuft nichts."), await connection.NextChat());

		await Language(owner, "en");
		connection.Say("!skip");
		Assert.Equal(new SentChat(Alice, "Nothing is playing."), await connection.NextChat());
	}

	private static async Task Language(HttpClient owner, string code) =>
		(await owner.Put("/api/v1/server/settings", new { language = new { code } })).EnsureSuccessStatusCode();
}
