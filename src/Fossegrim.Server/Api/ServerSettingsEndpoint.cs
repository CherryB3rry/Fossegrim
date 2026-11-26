using System.Security.Claims;
using Fossegrim.Contracts;
using Fossegrim.Core.Settings;
using Fossegrim.Server.Authentication;
using Fossegrim.Server.Networking;
using ServerSettings = Fossegrim.Core.Settings.ServerSettings;

namespace Fossegrim.Server.Api;

internal static partial class ServerSettingsEndpoint
{
	public static void MapServerSettings(this IEndpointRouteBuilder api)
	{
		api.MapGet("/server/settings", Read);
		api.MapPut("/server/settings", Change);
	}

	private static IResult Read(ClaimsPrincipal user, ServerSettingsService service, ListenAddress listen) =>
		Answer(user, service.Read(user.DeviceRole()), listen);

	private static IResult Change(
		ServerSettingsRequest request, ClaimsPrincipal user, ServerSettingsService service, ListenAddress listen,
		ILoggerFactory loggers)
	{
		var changed = service.Change(user.DeviceRole(), settings => Apply(request, settings));
		if (changed is not null)
			LogChanged(loggers.CreateLogger(typeof(ServerSettingsEndpoint).FullName!),
				user.FindFirstValue(ClaimTypes.Name)!, changed.NetworkAccess, changed.LogLevel);
		return Answer(user, changed, listen);
	}

	private static ServerSettings Apply(ServerSettingsRequest request, ServerSettings settings) => settings with
	{
		NetworkAccess = request.NetworkAccess?.Enabled ?? settings.NetworkAccess,
		LogLevel = request.Logging?.Level.ToCore() ?? settings.LogLevel,
	};

	private static IResult Answer(ClaimsPrincipal user, ServerSettings? settings, ListenAddress listen) => settings is null
		? TypedResults.Problem(
			statusCode: StatusCodes.Status403Forbidden,
			detail: $"Role {user.DeviceRole()} may not read or change server settings.")
		: TypedResults.Ok(new ServerSettingsResponse(
			new NetworkAccessResponse(settings.NetworkAccess, listen.IsNetworkAccess, listen.IsSetAtStart),
			new LoggingSettings(settings.LogLevel.ToContract())));

	[LoggerMessage(LogLevel.Information, "{Device} changed the server settings: network access {NetworkAccess}, log level {LogLevel}")]
	private static partial void LogChanged(ILogger logger, string device, bool networkAccess, Core.Settings.ServerLogLevel logLevel);
}
