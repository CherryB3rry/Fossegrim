using System.Security.Claims;
using Fossegrim.Contracts;
using Fossegrim.Core.Devices;
using Fossegrim.Server.Pairing;
using Fossegrim.Server.Storage;

namespace Fossegrim.Server.Api;

internal static partial class DeviceEndpoints
{
	public static void MapDevices(this IEndpointRouteBuilder api)
	{
		api.MapPost("/pairing-codes", CreatePairingCode);

		var devices = api.MapGroup("/devices");

		devices.MapGet("", (DeviceService service, ClaimsPrincipal user) =>
			service.List(user.ToRequester()).ToHttp(list => TypedResults.Ok(list.ToContract())));

		devices.MapPatch("/{id:guid}", (Guid id, ChangeDeviceRequest request, DeviceService service, ClaimsPrincipal user, ILoggerFactory loggers) =>
			service.Change(id, new DeviceChange(request.Name, request.Role?.ToCore()), user.ToRequester()).ToHttp(device =>
			{
				LogChanged(Logger(loggers), user.Name(), device.Id, device.Name, device.Role);
				return TypedResults.Ok(device.ToContract());
			}));

		devices.MapDelete("/{id:guid}", (Guid id, DeviceService service, ClaimsPrincipal user, ILoggerFactory loggers) =>
			service.Revoke(id, user.ToRequester()).ToHttp(device =>
			{
				LogRevoked(Logger(loggers), user.Name(), device.Name, device.Id);
				return TypedResults.NoContent();
			}));
	}

	/// <param name="request">Without a body the code is for an Operator.</param>
	private static IResult CreatePairingCode(
		CreatePairingCodeRequest? request, PairingService pairing, ServerAddressStore serverAddress, ClaimsPrincipal user,
		ILoggerFactory loggers) =>
		pairing.CreateCode((request?.Role ?? Contracts.DeviceRole.Operator).ToCore(), user.ToRequester()).ToHttp(code =>
		{
			// Saved by the running server once it is reachable.
			var address = serverAddress.Load() ?? throw new InvalidOperationException("The address of the server is not known.");
			LogCodeCreated(Logger(loggers), user.Name(), code.Role);
			return TypedResults.Ok(new PairingCodeResponse(
				code.Text, code.Role.ToContract(), code.ExpiresAt, PairingLinkOutput.PairingLink(address, code.Text)));
		});

	private static string Name(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.Name)!;

	private static ILogger Logger(ILoggerFactory loggers) => loggers.CreateLogger(typeof(DeviceEndpoints).FullName!);

	// Never the code itself.
	[LoggerMessage(LogLevel.Information, "{Device} created a pairing code for a new {Role} device")]
	private static partial void LogCodeCreated(ILogger logger, string device, Core.Devices.DeviceRole role);

	[LoggerMessage(LogLevel.Information, "{Device} changed device {DeviceId}: name {DeviceName}, role {Role}")]
	private static partial void LogChanged(ILogger logger, string device, Guid deviceId, string deviceName, Core.Devices.DeviceRole role);

	[LoggerMessage(LogLevel.Information, "{Device} revoked device {DeviceName} ({DeviceId})")]
	private static partial void LogRevoked(ILogger logger, string device, string deviceName, Guid deviceId);
}
