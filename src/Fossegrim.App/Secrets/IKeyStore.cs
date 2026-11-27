namespace Fossegrim.App.Secrets;

/// <summary>Port: the key store of the operating system, which keeps secrets of the user away from other programs.</summary>
public interface IKeyStore
{
	/// <summary>Replaces what is stored for the account.</summary>
	/// <exception cref="KeyStoreUnavailableException"/>
	void Write(string account, string secret);

	/// <returns><c>null</c> when nothing is stored for the account.</returns>
	/// <exception cref="KeyStoreUnavailableException"/>
	string? Read(string account);

	/// <summary>Does nothing when nothing is stored for the account.</summary>
	/// <exception cref="KeyStoreUnavailableException"/>
	void Delete(string account);
}

/// <summary>The key store is missing or did not answer.</summary>
public sealed class KeyStoreUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
