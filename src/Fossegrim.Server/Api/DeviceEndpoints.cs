using System.Security.Claims;
using Fossegrim.Contracts;
using Fossegrim.Core.Devices;
using Fossegrim.Server.Pairing;
using Fossegrim.Server.Storage;

namespace Fossegrim.Server.Api;

internal static class DeviceEndpoints
{
	public static void MapDevices(this IEndpointRouteBuilder api)
	{
		api.MapPost("/pairing-codes", CreatePairingCode);

		var devices = api.MapGroup("/devices");

		devices.MapGet("", (DeviceService service, ClaimsPrincipal user) =>
			service.List(user.ToRequester()).ToHttp(list => TypedResults.Ok(list.ToContract())));

		devices.MapPatch("/{id:guid}", (Guid id, ChangeDeviceRequest request, DeviceService service, ClaimsPrincipal user) =>
			service.Change(id, new DeviceChange(request.Name, request.Role?.ToCore()), user.ToRequester())
			.ToHttp(device => TypedResults.Ok(device.ToContract())));

		devices.MapDelete("/{id:guid}", (Guid id, DeviceService service, ClaimsPrincipal user) =>
			service.Revoke(id, user.ToRequester()).ToHttp(_ => TypedResults.NoContent()));
	}

	/// <param name="request">Without a body the code is for an Operator.</param>
	private static IResult CreatePairingCode(
		CreatePairingCodeRequest? request, PairingService pairing, ServerAddressStore serverAddress, ClaimsPrincipal user) =>
		pairing.CreateCode((request?.Role ?? Contracts.DeviceRole.Operator).ToCore(), user.ToRequester()).ToHttp(code =>
		{
			// Saved by the running server once it is reachable.
			var address = serverAddress.Load() ?? throw new InvalidOperationException("The address of the server is not known.");
			return TypedResults.Ok(new PairingCodeResponse(
				code.Text, code.Role.ToContract(), code.ExpiresAt, PairingLinkOutput.PairingLink(address, code.Text)));
		});
}
