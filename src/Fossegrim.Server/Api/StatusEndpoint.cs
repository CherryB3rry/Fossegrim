using System.Reflection;
using Fossegrim.Contracts;
using Fossegrim.Core.Devices;

namespace Fossegrim.Server.Api;

internal static class StatusEndpoint
{
	private static readonly string Version = typeof(StatusEndpoint).Assembly
		.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

	public static void MapStatus(this IEndpointRouteBuilder api)
	{
		api.MapGet("/status", (PairedDevices devices) =>
			new StatusResponse(Version, devices.AnyEverPaired ? SetupState.Paired : SetupState.NotPaired))
			.AllowAnonymous();
	}
}
