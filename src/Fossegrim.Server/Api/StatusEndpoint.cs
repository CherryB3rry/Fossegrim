using Fossegrim.Contracts;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Devices;
using Fossegrim.Media.Tools;

namespace Fossegrim.Server.Api;

internal static class StatusEndpoint
{
	public static void MapStatus(this IEndpointRouteBuilder api)
	{
		api.MapGet("/status", Status).AllowAnonymous();
	}

	private static StatusResponse Status(PairedDevices devices, BotService bots, ToolManager tools)
	{
		var (total, connected) = bots.Count();
		var count = new Contracts.BotCount(total, connected);
		var found = tools.Status.ToContract();
		return devices.AnyEverPaired switch
		{
			true => new StatusResponse(ServerVersion.Text, Health.Healthy, SetupState.Paired, count, found),
			false => new StatusResponse(ServerVersion.Text, Health.Healthy, SetupState.NotPaired, count, found),
			null => new StatusResponse(ServerVersion.Text, Health.Unhealthy, null, count, found),
		};
	}
}
