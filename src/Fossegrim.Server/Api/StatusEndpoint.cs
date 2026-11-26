using Fossegrim.Contracts;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Devices;

namespace Fossegrim.Server.Api;

internal static class StatusEndpoint
{
	public static void MapStatus(this IEndpointRouteBuilder api)
	{
		api.MapGet("/status", Status).AllowAnonymous();
	}

	private static StatusResponse Status(PairedDevices devices, BotService bots)
	{
		var (total, connected) = bots.Count();
		var count = new Contracts.BotCount(total, connected);
		return devices.AnyEverPaired switch
		{
			true => new StatusResponse(ServerVersion.Text, Health.Healthy, SetupState.Paired, count),
			false => new StatusResponse(ServerVersion.Text, Health.Healthy, SetupState.NotPaired, count),
			null => new StatusResponse(ServerVersion.Text, Health.Unhealthy, null, count),
		};
	}
}
