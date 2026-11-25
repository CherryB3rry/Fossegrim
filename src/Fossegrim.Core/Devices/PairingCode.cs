using System.Security.Cryptography;
using System.Text;

namespace Fossegrim.Core.Devices;

/// <summary>A pairing code that was handed out. The code itself is not kept, only its hash.</summary>
public sealed record PairingCode(string Hash, DeviceRole Role, DateTimeOffset ExpiresAt, int Failures)
{
	public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

	private const int MaxFailures = 10;
	private const int Length = 8;

	// Without look-alikes: no 0/O, no 1/I/L.
	private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

	internal bool IsUsable(DateTimeOffset now) => now < ExpiresAt && Failures < MaxFailures;

	internal static string CreateText() => RandomNumberGenerator.GetString(Alphabet, Length).Insert(Length / 2, "-");

	/// <summary>Ignores how the code was typed: upper or lower case, with or without dash and spaces.</summary>
	internal static string HashOf(string text)
	{
		var normalized = string.Concat(text.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();
		return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
	}
}
