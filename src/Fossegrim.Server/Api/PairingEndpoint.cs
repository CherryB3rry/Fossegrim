using System.Globalization;
using Fossegrim.Contracts;
using Fossegrim.Core.Devices;
using Fossegrim.Server.Authentication;

namespace Fossegrim.Server.Api;

internal static partial class PairingEndpoint
{
	public static void MapPairing(this IEndpointRouteBuilder api)
	{
		api.MapPost("/pairing", Pair).AllowAnonymous();
	}

	private static IResult Pair(PairingRequest request, PairingService pairing, HttpResponse response, ILoggerFactory loggers)
	{
		var logger = loggers.CreateLogger(typeof(PairingEndpoint).FullName!);
		if (string.IsNullOrWhiteSpace(request.Code))
			return BadRequest("The pairing code is missing.");

		// The only moment the token is known in clear text.
		var token = DeviceToken.Create();
		switch (pairing.Pair(request.Code, request.DeviceName ?? "", DeviceToken.Hash(token)))
		{
		case PairingResult.Paired(var device):
			LogPaired(logger, device.Role, device.Name, device.Id);
			return TypedResults.Ok(new PairingResponse(device.Id, token, device.Role.ToContract()));

		case PairingResult.InvalidDeviceName:
			return BadRequest($"The device name must have 1 to {Device.MaxNameLength} characters and no control characters.");

		case PairingResult.Paused(var retryAfter):
			LogPaused(logger);
			response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
			return TypedResults.Problem(
				statusCode: StatusCodes.Status429TooManyRequests,
				detail: "Too many wrong pairing codes. Pairing is paused for a moment.");

		default:
			LogRefused(logger);
			return TypedResults.Problem(
				statusCode: StatusCodes.Status403Forbidden,
				detail: "The pairing code is wrong, already used or no longer valid.");
		}
	}

	private static IResult BadRequest(string detail) =>
		TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, detail: detail);

	[LoggerMessage(LogLevel.Information, "Paired a new {Role} device named {DeviceName} ({DeviceId})")]
	private static partial void LogPaired(ILogger logger, Core.Devices.DeviceRole role, string deviceName, Guid deviceId);

	// Never the code: it may be a valid one that was typed with a mistake.
	[LoggerMessage(LogLevel.Information, "A pairing code was refused: wrong, already used or no longer valid")]
	private static partial void LogRefused(ILogger logger);

	[LoggerMessage(LogLevel.Warning, "Pairing is paused after too many wrong codes")]
	private static partial void LogPaused(ILogger logger);
}
