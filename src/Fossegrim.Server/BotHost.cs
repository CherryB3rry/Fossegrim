using Fossegrim.Core.Bots;

namespace Fossegrim.Server;

/// <summary>Runs the bots as long as the server runs.</summary>
internal sealed class BotHost(BotManager manager) : IHostedService
{
	public Task StartAsync(CancellationToken cancellationToken)
	{
		manager.Start();
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken cancellationToken) => manager.StopAsync(cancellationToken);
}
