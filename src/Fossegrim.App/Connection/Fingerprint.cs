using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Fossegrim.App.Connection;

/// <summary>The SHA-256 of a certificate in DER form, as the pairing link of the server carries it.</summary>
public sealed record Fingerprint
{
	private const string Algorithm = "sha256:";

	/// <summary>How many characters a user compares who typed the code instead of pasting the link.</summary>
	public const int ShownLength = 16;

	private Fingerprint(string hex) => Hex = hex;

	/// <summary>Lower-case hex.</summary>
	public string Hex { get; }

	/// <summary>The start of the fingerprint as the printed link shows it after <c>fp=sha256:</c>.</summary>
	public string FirstCharacters => Hex[..ShownLength];

	public static Fingerprint Of(X509Certificate certificate) =>
		new(Convert.ToHexStringLower(SHA256.HashData(certificate.GetRawCertData())));

	/// <param name="text">As in the link: <c>sha256:</c> and 64 hex digits.</param>
	public static bool TryParse(string? text, [NotNullWhen(true)] out Fingerprint? fingerprint)
	{
		fingerprint = null;
		if (text is null || !text.StartsWith(Algorithm, StringComparison.OrdinalIgnoreCase))
			return false;
		var hex = text[Algorithm.Length..];
		if (hex.Length != 2 * SHA256.HashSizeInBytes || !hex.All(char.IsAsciiHexDigit))
			return false;
		fingerprint = new Fingerprint(hex.ToLowerInvariant());
		return true;
	}

	public override string ToString() => Algorithm + Hex;
}
