using System.Globalization;
using Fossegrim.Contracts;
using Fossegrim.Core.Devices;
using Fossegrim.Server.Authentication;

namespace Fossegrim.Server.Api;

internal static class PairingEndpoint
{
	public static void MapPairing(this IEndpointRouteBuilder api)
	{
		api.MapPost("/pairing", Pair).AllowAnonymous();
	}

	private static IResult Pair(PairingRequest request, PairingService pairing, HttpResponse response)
	{
		if (string.IsNullOrWhiteSpace(request.Code))
			return BadRequest("The pairing code is missing.");

		// The only moment the token is known in clear text.
		var token = DeviceToken.Create();
		switch (pairing.Pair(request.Code, request.DeviceName ?? "", DeviceToken.Hash(token)))
		{
		case PairingResult.Paired(var device):
			return TypedResults.Ok(new PairingResponse(device.Id, token, device.Role.ToContract()));

		case PairingResult.InvalidDeviceName:
			return BadRequest($"The device name must have 1 to {Device.MaxNameLength} characters and no control characters.");

		case PairingResult.Paused(var retryAfter):
			response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
			return TypedResults.Problem(
				statusCode: StatusCodes.Status429TooManyRequests,
				detail: "Too many wrong pairing codes. Pairing is paused for a moment.");

		default:
			return TypedResults.Problem(
				statusCode: StatusCodes.Status403Forbidden,
				detail: "The pairing code is wrong, already used or no longer valid.");
		}
	}

	private static IResult BadRequest(string detail) =>
		TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, detail: detail);
}
