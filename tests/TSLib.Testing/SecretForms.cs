using System.Text;
using TSLib.Commands;

namespace TSLib.Testing;

/// <summary>The forms in which a secret could end up in a log: as it is, escaped for a command, as bytes in hex or base64.</summary>
public static class SecretForms
{
	public static IEnumerable<string> Of(string secret)
	{
		var bytes = Encoding.UTF8.GetBytes(secret);
		var hex = Convert.ToHexString(bytes);
		return new[]
		{
			secret,
			TsString.Escape(secret),
			hex,
			hex.ToLowerInvariant(),
			string.Join(' ', Enumerable.Range(0, bytes.Length).Select(i => hex.Substring(2 * i, 2))),
			Convert.ToBase64String(bytes),
		}.Distinct();
	}

	/// <summary>The first secret that appears in the text in any of its forms, or <c>null</c>.</summary>
	public static string? FindIn(string text, IEnumerable<string> secrets) =>
		secrets.FirstOrDefault(secret => Of(secret).Any(form => text.Contains(form, StringComparison.Ordinal)));
}
