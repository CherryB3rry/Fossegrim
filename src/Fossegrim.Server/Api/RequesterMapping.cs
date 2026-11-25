using System.Security.Claims;
using Fossegrim.Core;
using Fossegrim.Core.Devices;

namespace Fossegrim.Server.Api;

internal static class RequesterMapping
{
	/// <summary>The device that sent an authenticated request.</summary>
	public static Requester ToRequester(this ClaimsPrincipal user) => new(
		user.FindFirstValue(ClaimTypes.NameIdentifier)!,
		user.FindFirstValue(ClaimTypes.Name)!,
		Enum.Parse<DeviceRole>(user.FindFirstValue(ClaimTypes.Role)!) switch
		{
			DeviceRole.Owner => RequesterRole.Owner,
			DeviceRole.Operator => RequesterRole.Operator,
			var role => throw new InvalidOperationException($"Unknown device role {role}"),
		});
}
