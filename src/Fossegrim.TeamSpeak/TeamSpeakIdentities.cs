using Fossegrim.Core.Bots;
using TSLib.Full;

namespace Fossegrim.TeamSpeak;

/// <summary>Identities are kept in the form the TeamSpeak client uses, which contains the key offset.</summary>
public sealed class TeamSpeakIdentities : IVoiceIdentities
{
	private const int SecurityLevel = 8;

	public Secret Create() => new(IdentityData.GenerateNewIdentity(SecurityLevel).ToTsIdentity());

	public Secret? Import(Secret identity, ulong keyOffset) =>
		Read(identity, keyOffset) is { } data ? new Secret(data.ToTsIdentity()) : null;

	internal static IdentityData? Read(Secret identity, ulong keyOffset = 0)
	{
		try
		{
			if (!IdentityData.FromAny(identity.Reveal().Trim(), keyOffset).GetOk(out var data))
				return null;
			// Fails when the key is not a point on the curve.
			_ = data.ClientUid;
			return data;
		}
		catch (Exception)
		{
			return null;
		}
	}
}
