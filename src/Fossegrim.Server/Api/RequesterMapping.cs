using System.Security.Claims;
using Fossegrim.Core;
using Fossegrim.Core.Devices;
using Fossegrim.Server.Authentication;

namespace Fossegrim.Server.Api;

internal static class RequesterMapping
{
	/// <summary>The device that sent an authenticated request, as it was when the request was authenticated.</summary>
	public static Requester ToRequester(this ClaimsPrincipal user) => new(
		user.FindFirstValue(ClaimTypes.NameIdentifier)!,
		user.FindFirstValue(ClaimTypes.Name)!,
		user.DeviceRole().ToRequesterRole());

	public static Requester ToRequester(this Device device) => new(device.Id.ToString(), device.Name, device.Role.ToRequesterRole());

	public static RequesterRole ToRequesterRole(this DeviceRole role) => role switch
	{
		DeviceRole.Owner => RequesterRole.Owner,
		DeviceRole.Operator => RequesterRole.Operator,
		_ => throw new InvalidOperationException($"Unknown device role {role}"),
	};
}
