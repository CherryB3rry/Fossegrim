using System.Collections.Immutable;

namespace Fossegrim.Core.Bots;

/// <summary>Creates the bots and holds them until the server stops.</summary>
public sealed class BotManager(
	IBotStore store,
	IBotSecretStore secretStore,
	IVoiceConnectionFactory voiceConnections,
	IBotEventSink events,
	TimeProvider time)
{
	private ImmutableList<Bot> bots = [];

	/// <summary>Oldest first.</summary>
	internal IReadOnlyList<Bot> All => bots;

	/// <summary>Brings back the bots of earlier runs. Called once, before anything else.</summary>
	public void Start()
	{
		foreach (var (id, settings) in store.LoadAll())
			Add(id, new BotConfiguration(settings, secretStore.Load(id)));
	}

	/// <summary>Takes all bots off their servers.</summary>
	public Task StopAsync(CancellationToken cancellationToken) =>
		Task.WhenAll(bots.Select(bot => bot.StopAsync())).WaitAsync(cancellationToken);

	internal Bot? Find(Guid id) => bots.Find(bot => bot.Id == id);

	internal Bot Create(BotConfiguration configuration)
	{
		var id = Guid.NewGuid();
		secretStore.Save(id, configuration.Secrets);
		store.Add(new StoredBot(id, configuration.Settings), time.GetUtcNow());
		return Add(id, configuration);
	}

	private Bot Add(Guid id, BotConfiguration configuration)
	{
		var bot = new Bot(id, configuration, changed => Save(id, changed), voiceConnections.Create(), events, time);
		ImmutableInterlocked.Update(ref bots, all => all.Add(bot));
		return bot;
	}

	private void Save(Guid id, BotConfiguration configuration)
	{
		secretStore.Save(id, configuration.Secrets);
		store.Save(new StoredBot(id, configuration.Settings));
	}
}
