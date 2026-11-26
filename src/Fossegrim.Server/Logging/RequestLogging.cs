using System.Security.Claims;

namespace Fossegrim.Server.Logging;

/// <summary>Logs every request with its answer at Debug. Not the query: it is the place where clients put tokens they cannot send in a header.</summary>
internal static partial class RequestLogging
{
	public static void UseRequestLogging(this WebApplication app)
	{
		var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(RequestLogging).FullName!);
		app.Use(async (context, next) =>
		{
			try
			{
				await next(context);
			}
			finally
			{
				if (logger.IsEnabled(LogLevel.Debug))
					LogRequest(logger, context.Request.Method, context.Request.Path, context.Response.StatusCode,
						context.User.FindFirstValue(ClaimTypes.Name) ?? "no device");
			}
		});
	}

	[LoggerMessage(LogLevel.Debug, "{Method} {Path} by {Device}: {Status}")]
	private static partial void LogRequest(ILogger logger, string method, PathString path, int status, string device);
}
