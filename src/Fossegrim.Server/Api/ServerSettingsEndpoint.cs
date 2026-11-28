using System.Security.Claims;
using Fossegrim.Contracts;
using Fossegrim.Core.Settings;
using Fossegrim.Server.Networking;
using ServerSettings = Fossegrim.Core.Settings.ServerSettings;

namespace Fossegrim.Server.Api;

internal static partial class ServerSettingsEndpoint
{
	public static void MapServerSettings(this IEndpointRouteBuilder api)
	{
		api.MapGet("/server/settings", Read);
		api.MapPut("/server/settings", Change);
		api.MapPost("/server/tool-checks", CheckTools);
	}

	/// <summary>Has the tools checked now; answers with them as <c>GET /api/v1/status</c> shows them after the check.</summary>
	private static async Task<IResult> CheckTools(
		ClaimsPrincipal user, ServerSettingsService service, Media.Tools.ToolManager tools, CancellationToken cancellationToken) =>
		(await service.CheckTools(user.ToRequester(), cancellationToken)).ToHttp(_ => TypedResults.Ok(tools.Status.ToContract()));

	private static IResult Read(ClaimsPrincipal user, ServerSettingsService service, ListenAddress listen) =>
		service.Read(user.ToRequester()).ToHttp(settings => Answer(settings, listen));

	private static IResult Change(
		ServerSettingsRequest request, ClaimsPrincipal user, ServerSettingsService service, ListenAddress listen,
		ILoggerFactory loggers)
	{
		var change = new ServerSettingsChange(
			request.NetworkAccess?.Enabled, request.Logging?.Level.ToCore(), request.Playlists?.Limit, request.YtDlp?.ToCore(),
			request.NowPlayingMessage?.Enabled, request.Language?.Code.ToCore());
		return service.Change(change, user.ToRequester()).ToHttp(changed =>
		{
			LogChanged(loggers.CreateLogger(typeof(ServerSettingsEndpoint).FullName!),
				user.FindFirstValue(ClaimTypes.Name)!, changed.NetworkAccess, changed.LogLevel, changed.PlaylistLimit, changed.Tools,
				changed.NowPlayingMessage, changed.Language);
			return Answer(changed, listen);
		});
	}

	private static IResult Answer(ServerSettings settings, ListenAddress listen) =>
		TypedResults.Ok(new ServerSettingsResponse(
			new NetworkAccessResponse(settings.NetworkAccess, listen.IsNetworkAccess, listen.IsSetAtStart),
			new LoggingSettings(settings.LogLevel.ToContract()),
			new PlaylistSettings(settings.PlaylistLimit),
			settings.Tools.ToContract(),
			new NowPlayingMessageSettings(settings.NowPlayingMessage),
			new LanguageSettings(settings.Language.ToContract())));

	[LoggerMessage(LogLevel.Information,
		"{Device} changed the server settings: network access {NetworkAccess}, log level {LogLevel}, playlist limit {PlaylistLimit}, tools {Tools}, now playing message {NowPlayingMessage}, language {Language}")]
	private static partial void LogChanged(
		ILogger logger, string device, bool networkAccess, Core.Settings.ServerLogLevel logLevel, int playlistLimit,
		Core.Settings.ToolSettings tools, bool nowPlayingMessage, Core.Settings.Language language);
}
