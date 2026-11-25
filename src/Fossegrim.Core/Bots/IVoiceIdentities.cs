namespace Fossegrim.Core.Bots;

/// <summary>Port: the identities a bot uses on voice servers. What is inside is known to the adapter only.</summary>
public interface IVoiceIdentities
{
	Secret Create();

	/// <summary>Reads an identity from another program.</summary>
	/// <param name="keyOffset">The key offset of identities that are kept without it.</param>
	/// <returns><c>null</c> when it is not a valid identity.</returns>
	Secret? Import(Secret identity, ulong keyOffset);
}
