using Fossegrim.Contracts;
using Fossegrim.Media.Tools;
using Fossegrim.Server.Events;

namespace Fossegrim.Server;

/// <summary>Checks the tools as long as the server runs, and tells the apps when yt-dlp is too old.</summary>
internal sealed class ToolChecks(ToolManager tools, EventConnections events) : IHostedService
{
	public Task StartAsync(CancellationToken cancellationToken)
	{
		tools.YtDlpTooOld += OnYtDlpTooOld;
		tools.Start();
		return Task.CompletedTask;
	}

	public async Task StopAsync(CancellationToken cancellationToken)
	{
		tools.YtDlpTooOld -= OnYtDlpTooOld;
		await tools.StopAsync();
	}

	private void OnYtDlpTooOld(bool updating) => events.Notify(new Notification(
		NotificationKind.YtDlpTooOld,
		updating
			? "yt-dlp is too old for YouTube. The server looks for a newer one."
			: "yt-dlp is too old for YouTube. Update it, or let the server keep its own copy.",
		BotId: null));
}
