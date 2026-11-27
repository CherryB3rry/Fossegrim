using System.Security.Claims;
using Fossegrim.Core;

namespace Fossegrim.Server.Api;

internal static partial class ShutdownEndpoint
{
	public static void MapShutdown(this IEndpointRouteBuilder api)
	{
		api.MapPost("/server/shutdown", Shutdown);
	}

	/// <summary>
	/// Stops the host once the answer is out. The host takes every bot off its server, and the program ends without
	/// error, so that no service manager starts it again.
	/// </summary>
	private static IResult Shutdown(
		ClaimsPrincipal user, ServerShutdown shutdown, IHostApplicationLifetime lifetime, HttpContext context,
		ILoggerFactory loggers) =>
		shutdown.Request(user.ToRequester()).ToHttp(by =>
		{
			LogStopped(loggers.CreateLogger(typeof(ShutdownEndpoint).FullName!), by.Name);
			context.Response.OnCompleted(() =>
			{
				lifetime.StopApplication();
				return Task.CompletedTask;
			});
			return TypedResults.Accepted((string?)null);
		});

	[LoggerMessage(LogLevel.Information, "{Device} stopped the server")]
	private static partial void LogStopped(ILogger logger, string device);
}
