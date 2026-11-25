using System.Security.Claims;
using Fossegrim.Contracts;
using Fossegrim.Core.Bots;
using BotSettings = Fossegrim.Core.Bots.BotSettings;

namespace Fossegrim.Server.Api;

internal static class BotEndpoints
{
	public static void MapBots(this IEndpointRouteBuilder api)
	{
		var bots = api.MapGroup("/bots");

		bots.MapGet("", (BotService service, ClaimsPrincipal user) =>
			service.List(user.ToRequester()).ToHttp(list => TypedResults.Ok(list.Select(state => state.ToSummary()))));

		bots.MapPost("", (CreateBotRequest request, BotService service, ClaimsPrincipal user) =>
			service.Create(
				new BotSettings(request.ServerAddress ?? "", request.Nickname ?? "", request.Channel),
				Passwords(request.ServerPassword, request.ChannelPassword),
				user.ToRequester())
			.ToHttp(state => TypedResults.Created($"/api/v1/bots/{state.Id}/state", state.ToContract())));

		bots.MapGet("/{id:guid}/state", (Guid id, BotService service, ClaimsPrincipal user) =>
			service.State(id, user.ToRequester()).ToHttp(state => TypedResults.Ok(state.ToContract())));

		bots.MapPost("/{id:guid}/connect", async (Guid id, BotService service, ClaimsPrincipal user) =>
			(await service.Connect(id, user.ToRequester())).ToHttp(Accepted));

		bots.MapPost("/{id:guid}/disconnect", async (Guid id, BotService service, ClaimsPrincipal user) =>
			(await service.Disconnect(id, user.ToRequester())).ToHttp(Accepted));

		bots.MapGet("/{id:guid}/settings", (Guid id, BotService service, ClaimsPrincipal user) =>
			service.Configuration(id, user.ToRequester()).ToHttp(current => TypedResults.Ok(current.ToContract())));

		bots.MapPut("/{id:guid}/settings", async (Guid id, ChangeBotSettingsRequest request, BotService service, ClaimsPrincipal user) =>
			(await service.Configure(
				id,
				new BotSettings(request.ServerAddress ?? "", request.Nickname ?? "", request.Channel),
				Passwords(request.ServerPassword, request.ChannelPassword),
				user.ToRequester()))
			.ToHttp(changed => TypedResults.Ok(changed.ToContract())));

		bots.MapPut("/{id:guid}/identity", async (Guid id, ImportIdentityRequest request, BotService service, ClaimsPrincipal user) =>
			(await service.ImportIdentity(id, new Secret(request.Identity ?? ""), request.KeyOffset, user.ToRequester()))
			.ToHttp(_ => TypedResults.NoContent()));
	}

	/// <summary>The bot has started what was asked for; its state will tell how that goes on.</summary>
	private static IResult Accepted(Core.Bots.BotState state) =>
		TypedResults.Accepted($"/api/v1/bots/{state.Id}/state", state.ToContract());

	private static PasswordChanges Passwords(string? serverPassword, string? channelPassword) =>
		new(ToSecret(serverPassword), ToSecret(channelPassword));

	private static Secret? ToSecret(string? value) => value is null ? null : new Secret(value);
}
