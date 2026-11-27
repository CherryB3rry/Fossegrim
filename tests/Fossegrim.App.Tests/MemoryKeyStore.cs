using System.Collections.Concurrent;
using Fossegrim.App.Secrets;

namespace Fossegrim.App.Tests;

/// <summary>The key store of the operating system, kept in memory. It may also be missing.</summary>
internal sealed class MemoryKeyStore : IKeyStore
{
	private readonly ConcurrentDictionary<string, string> secrets = new();

	/// <summary>Whether the machine has a key store at all.</summary>
	public bool Available { get; set; } = true;

	public IReadOnlyDictionary<string, string> Secrets => secrets;

	public void Write(string account, string secret)
	{
		ThrowIfMissing();
		secrets[account] = secret;
	}

	public string? Read(string account)
	{
		ThrowIfMissing();
		return secrets.GetValueOrDefault(account);
	}

	public void Delete(string account)
	{
		ThrowIfMissing();
		secrets.TryRemove(account, out _);
	}

	private void ThrowIfMissing()
	{
		if (!Available)
			throw new KeyStoreUnavailableException("No key store on this machine.");
	}
}
