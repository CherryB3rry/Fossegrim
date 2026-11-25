using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Fossegrim.Server.Authentication;

/// <summary>The random secret that identifies one paired device. The core only ever sees its hash.</summary>
internal static class DeviceToken
{
	private const int Bits = 256;

	public static string Create() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(Bits / 8));

	public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
