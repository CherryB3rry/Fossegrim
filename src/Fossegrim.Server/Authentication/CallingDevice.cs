using System.Security.Claims;
using Fossegrim.Core.Devices;

namespace Fossegrim.Server.Authentication;

internal static class CallingDevice
{
	/// <summary>The role of the device that sent an authenticated request.</summary>
	public static DeviceRole DeviceRole(this ClaimsPrincipal user) =>
		Enum.Parse<DeviceRole>(user.FindFirstValue(ClaimTypes.Role)!);
}
