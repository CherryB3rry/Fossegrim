using Fossegrim.Contracts;

namespace Fossegrim.Server.Tests;

/// <summary>One bot as a client of the API sees it.</summary>
internal sealed class BotClient(HttpClient client, Guid id)
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	public Guid Id => id;

	public string Path => $"/api/v1/bots/{id}";

	/// <summary>Creates a bot and returns it.</summary>
	public static async Task<BotClient> Create(HttpClient owner, object settings)
	{
		using var response = await owner.Post("/api/v1/bots", settings);
		return new BotClient(owner, (await response.Read<BotState>()).Id);
	}

	/// <summary>The same bot, seen by another client.</summary>
	public BotClient As(HttpClient other) => new(other, id);

	public Task<BotState> State() => client.Get<BotState>($"{Path}/state");

	public Task<HttpResponseMessage> Connect() => client.Post($"{Path}/connect");

	public Task<HttpResponseMessage> Disconnect() => client.Post($"{Path}/disconnect");

	public Task<HttpResponseMessage> Put(string path, object body) => client.Put($"{Path}/{path}", body);

	/// <summary>Waits until the bot has reacted to something that happened outside of the API.</summary>
	public async Task<BotState> Reaches(ConnectionState expected)
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		patience.CancelAfter(Patience);
		while (true)
		{
			var state = await State();
			if (state.Connection.State == expected)
				return state;
			Assert.False(patience.IsCancellationRequested, $"The bot is {state.Connection} instead of {expected}");
			await Task.Delay(5, TestContext.Current.CancellationToken);
		}
	}
}
