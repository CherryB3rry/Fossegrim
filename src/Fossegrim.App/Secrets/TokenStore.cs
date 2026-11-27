using System.Text.Json;

namespace Fossegrim.App.Secrets;

/// <summary>Where the token was stored.</summary>
/// <param name="FirstUseOfFile">Whether the private file was used for the first time, so that the user is told now.</param>
public sealed record TokenLocation(bool InPrivateFile, bool FirstUseOfFile);

/// <summary>
/// Keeps device tokens in the key store of the operating system. Without one, and only where allowed, in a file that
/// only the user can read.
/// </summary>
internal sealed class TokenStore(IKeyStore? keyStore, string privateFile, bool privateFileFallback)
{
	public TokenLocation Save(string account, string token)
	{
		if (keyStore is not null)
		{
			try
			{
				keyStore.Write(account, token);
				RemoveFromFile(account);
				return new TokenLocation(InPrivateFile: false, FirstUseOfFile: false);
			}
			catch (KeyStoreUnavailableException) when (privateFileFallback)
			{
			}
		}
		if (!privateFileFallback)
			throw new KeyStoreUnavailableException("This machine has no key store for the token.");

		var firstUse = !File.Exists(privateFile);
		var tokens = ReadFile();
		tokens[account] = token;
		WriteFile(tokens);
		return new TokenLocation(InPrivateFile: true, firstUse);
	}

	public string? Load(string account)
	{
		if (keyStore is not null)
		{
			try
			{
				if (keyStore.Read(account) is { } token)
					return token;
			}
			catch (KeyStoreUnavailableException) when (privateFileFallback)
			{
			}
		}
		return privateFileFallback ? ReadFile().GetValueOrDefault(account) : null;
	}

	public void Delete(string account)
	{
		if (keyStore is not null)
		{
			try
			{
				keyStore.Delete(account);
			}
			catch (KeyStoreUnavailableException) when (privateFileFallback)
			{
			}
		}
		RemoveFromFile(account);
	}

	private void RemoveFromFile(string account)
	{
		if (!File.Exists(privateFile))
			return;
		var tokens = ReadFile();
		if (tokens.Remove(account))
			WriteFile(tokens);
	}

	private Dictionary<string, string> ReadFile()
	{
		if (!File.Exists(privateFile))
			return [];
		return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(privateFile)) ?? [];
	}

	private void WriteFile(Dictionary<string, string> tokens) =>
		PrivateFile.Write(privateFile, JsonSerializer.Serialize(tokens));
}
