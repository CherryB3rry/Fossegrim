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

	/// <summary>The same bot with the same token, on another server that uses the same data directory.</summary>
	public BotClient On(InMemoryServer server) =>
		new(server.CreateClientWithToken(client.DefaultRequestHeaders.Authorization!.Parameter!), id);

	public Task<BotState> State() => client.Get<BotState>($"{Path}/state");

	public Task<HttpResponseMessage> Connect() => client.Post($"{Path}/connect");

	public Task<HttpResponseMessage> Disconnect() => client.Post($"{Path}/disconnect");

	public Task<HttpResponseMessage> Put(string path, object body) => client.Put($"{Path}/{path}", body);

	/// <summary>Waits until the bot has reacted to something that happened outside of the API.</summary>
	public Task<BotState> Reaches(ConnectionState expected) =>
		Has(state => state.Connection.State == expected, $"in state {expected}");

	/// <inheritdoc cref="Reaches"/>
	public async Task<BotState> Has(Func<BotState, bool> condition, string description = "as expected")
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		patience.CancelAfter(Patience);
		while (true)
		{
			var state = await State();
			if (condition(state))
				return state;
			Assert.False(patience.IsCancellationRequested, $"The bot is {state.Connection} instead of {description}");
			await Task.Delay(5, TestContext.Current.CancellationToken);
		}
	}
}
