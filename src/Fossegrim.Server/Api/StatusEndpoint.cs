using Fossegrim.Contracts;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Devices;
using Microsoft.Data.Sqlite;

namespace Fossegrim.Server.Api;

internal static partial class StatusEndpoint
{
	public static void MapStatus(this IEndpointRouteBuilder api)
	{
		api.MapGet("/status", Status).AllowAnonymous();
	}

	private static StatusResponse Status(PairedDevices devices, BotService bots, ILoggerFactory loggers)
	{
		var (total, connected) = bots.Count();
		var count = new Contracts.BotCount(total, connected);
		try
		{
			var setup = devices.AnyEverPaired ? SetupState.Paired : SetupState.NotPaired;
			return new StatusResponse(ServerVersion.Text, Health.Healthy, setup, count);
		}
		catch (SqliteException e)
		{
			LogDatabaseFailed(loggers.CreateLogger(typeof(StatusEndpoint).FullName!), e);
			return new StatusResponse(ServerVersion.Text, Health.Unhealthy, null, count);
		}
	}

	[LoggerMessage(LogLevel.Error, "The database cannot be read")]
	private static partial void LogDatabaseFailed(ILogger logger, Exception exception);
}
