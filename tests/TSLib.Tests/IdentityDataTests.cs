using TSLib.Full;

namespace TSLib.Tests;

/// <summary>
/// The expected values were recorded with Portable.BouncyCastle 1.9.0, the package TSLib used before
/// BouncyCastle.Cryptography. Stored identities must keep their public key and unique ID forever.
/// All keys are throwaway test identities that no bot uses.
/// </summary>
public class IdentityDataTests
{
	public static TheoryData<RecordedIdentity> RecordedIdentities { get; } =
	[
		new RecordedIdentity("high bit set in private key and public Y",
			PrivateOnly: "MCoDAgbAAgEgAiEA/nlJni5tVdlScGN7aNXC5c5W8wqv4dNYvyJWYa9H1qo=",
			PrivateAndPublic: "MG8DAgeAAgEgAiAqdarXd65TBVdtjqLFvzDRCfTAXuUd10Q0SMI4moRzGgIhAIEN+XOwRbdHHZQuPmtGTwofpitOisCJqkJy2NDPlfbPAiEA/nlJni5tVdlScGN7aNXC5c5W8wqv4dNYvyJWYa9H1qo=",
			TsIdentity: "254V8iF6ME5jsIqDqS6DdAnGrWg9vwxRUARke2IFRQlAeXMTTXBlcFRjIztHMwEEVGQBMHh4Bl1dYRwiUn0Jc3F1fBtpf0dmB114KT5gETEMFSJlR1hTFFxHLV4Xdn1ACHlJV35yY2xmYlBBaUVBL25sSm5pNXRWZGxTY0dON2FOWEM1YzVXOHdxdjRkTll2eUpXWWE5SDFxbz0=",
			PublicKey: "MEwDAgcAAgEgAiAqdarXd65TBVdtjqLFvzDRCfTAXuUd10Q0SMI4moRzGgIhAIEN+XOwRbdHHZQuPmtGTwofpitOisCJqkJy2NDPlfbP",
			Uid: "e76VPWoK2i6QszG50Ka9hdOtEAE=",
			KeyOffset: 254, SecurityLevel: 15),
		new RecordedIdentity("private key with leading zero bits",
			PrivateOnly: "MCkDAgbAAgEgAiAB3eWIaInIGNH+tcOtwqxiwORAi/z40X/v4y5Pw0beYw==",
			PrivateAndPublic: "MG0DAgeAAgEgAiABW4SWoK/lscEH07kGv0uGP41M9i4l/ER+OYRq68a22wIgZDs4fPSBpNcWcntmdgO6Kfc3dD9c56ZljN0IrP3l04cCIAHd5YhoicgY0f61w63CrGLA5ECL/PjRf+/jLk/DRt5j",
			TsIdentity: "292VOjhRvjek1mxvAlUGe3Sq5fN/d29aLR5cSlckeVMGXnITB0FwYwYGL1pbUgkaIWcaLGxjQwYKUlRXQn0GaHxDBlZhY3JEK1pnAgpFCQUGLlN6VlQGAHEKAQJSb1tbLQN5F2AFXzA0Y0NJQUhkNVlob2ljZ1kwZjYxdzYzQ3JHTEE1RUNML1BqUmYrL2pMay9EUnQ1ag==",
			PublicKey: "MEsDAgcAAgEgAiABW4SWoK/lscEH07kGv0uGP41M9i4l/ER+OYRq68a22wIgZDs4fPSBpNcWcntmdgO6Kfc3dD9c56ZljN0IrP3l04c=",
			Uid: "gO+JYrDLgglnaSZA7rhbIawH1fA=",
			KeyOffset: 292, SecurityLevel: 8),
		new RecordedIdentity("public X shorter than 32 bytes",
			PrivateOnly: "MCoDAgbAAgEgAiEA2efKi2VnFgs+uQArC/yoyoNvQTKCGIzyabUMfIbYXrY=",
			PrivateAndPublic: "MG4DAgeAAgEgAh8vG+nqL78aHAbKUWpDg5ZlrvVPgxzIN5a2qbTupVOxAiEAqp50jkx96PEzcd1n/s3z4vv5L+o/t1qHuAjK14cug5QCIQDZ58qLZWcWCz65ACsL/KjKg29BMoIYjPJptQx8hthetg==",
			TsIdentity: "368VIPP7rHZgQVKwJGSSEkHszmFNblR5UQlRcXUDejZmRXECAm5bQURhMgRKHCx7UVQDEldlR0BkfB4kXHEgQ0gFAlpaSAkCNXxKAgAACk4SUh8FRkEAKB5cTUNVRH9EIll7VARVRmc1UUNJUURaNThxTFpXY1dDejY1QUNzTC9LaktnMjlCTW9JWWpQSnB0UXg4aHRoZXRnPT0=",
			PublicKey: "MEsDAgcAAgEgAh8vG+nqL78aHAbKUWpDg5ZlrvVPgxzIN5a2qbTupVOxAiEAqp50jkx96PEzcd1n/s3z4vv5L+o/t1qHuAjK14cug5Q=",
			Uid: "+Kv79b5XRy9InQAiEgs+TMGEDq4=",
			KeyOffset: 368, SecurityLevel: 8),
		new RecordedIdentity("public Y shorter than 32 bytes",
			PrivateOnly: "MCoDAgbAAgEgAiEAmvX52NHk4vSV8OZcn3PCsZ8WtWh5jAoaGmvo83xEY2o=",
			PrivateAndPublic: "MG4DAgeAAgEgAiEA6tD1VZSZxDeh4EVFzqhkRZi10hVxqpB/bj9XIBiYdvICHxjVGqE7xHVL00TzwdEiA5VkKyIPNFZXKqbpnD5ajjMCIQCa9fnY0eTi9JXw5lyfc8Kxnxa1aHmMChoaa+jzfERjag==",
			TsIdentity: "137VNPnxaMv9xBKsIEagC2LDldjW7m1jPGJqQXAEWVd0Y3MfRlxcYWheU1NaMB1EFHceAV8IanlwWj8BQ30iekBaZHdAdQdMLW98UVRlHhYFJAxwBWFeL0x6Mnkib296ElFAC3QDUmpqTUNJUUNhOWZuWTBlVGk5Slh3NWx5ZmM4S3hueGExYUhtTUNob2FhK2p6ZkVSamFnPT0=",
			PublicKey: "MEsDAgcAAgEgAiEA6tD1VZSZxDeh4EVFzqhkRZi10hVxqpB/bj9XIBiYdvICHxjVGqE7xHVL00TzwdEiA5VkKyIPNFZXKqbpnD5ajjM=",
			Uid: "C12kdQ7MgY2BNjMTvAQ9a0rUTSg=",
			KeyOffset: 137, SecurityLevel: 10),
		new RecordedIdentity("private key shorter than 32 bytes",
			PrivateOnly: "MCgDAgbAAgEgAh9zvOEJ2Y0hvg19zzl131UyFcf0caht3l6FXJK6JqIt",
			PrivateAndPublic: "MGwDAgeAAgEgAiATwUI4u13YZ3BnBEONavLi5/9flENjxmZDv5WKJEcvoQIgQKxb8pZJsYpVwgEhH5W5+XimSzviMPj2QYqwnStUaPwCH3O84QnZjSG+DX3POXXfVTIVx/RxqG3eXoVckromoi0=",
			TsIdentity: "415VuuGddXP3thPlYWM+0PMCaEFe5/NAVwJpYwcjXyF0ensEQXheBh0OBA93KA9NCW91FQBmeXp3UBAKZH0GY3NIUAhBanpHPElmFgN0DClUNlAaaF5YN09FC3o0XwVgOkJHC2NCZmFQd0NIM084NFFuWmpTRytEWDNQT1hYZlZUSVZ4L1J4cUczZVhvVmNrcm9tb2kwPQ==",
			PublicKey: "MEsDAgcAAgEgAiATwUI4u13YZ3BnBEONavLi5/9flENjxmZDv5WKJEcvoQIgQKxb8pZJsYpVwgEhH5W5+XimSzviMPj2QYqwnStUaPw=",
			Uid: "W4r29vJdRRYpH2qdQZdN+Z5TNA8=",
			KeyOffset: 415, SecurityLevel: 11),
	];

	[Theory]
	[MemberData(nameof(RecordedIdentities))]
	public void LoadsPrivateOnlyKey(RecordedIdentity recorded)
		=> AssertMatches(recorded, IdentityData.FromAny(recorded.PrivateOnly, recorded.KeyOffset).Unwrap());

	[Theory]
	[MemberData(nameof(RecordedIdentities))]
	public void LoadsPrivateAndPublicKey(RecordedIdentity recorded)
		=> AssertMatches(recorded, IdentityData.FromAny(recorded.PrivateAndPublic, recorded.KeyOffset).Unwrap());

	[Theory]
	[MemberData(nameof(RecordedIdentities))]
	public void LoadsTeamSpeakClientIdentity(RecordedIdentity recorded)
		=> AssertMatches(recorded, IdentityData.FromAny(recorded.TsIdentity).Unwrap());

	[Fact]
	public void GeneratedIdentityLoadsAgain()
	{
		var generated = IdentityData.GenerateNewIdentity();

		var loaded = IdentityData.FromAny(generated.PrivateKeyString, generated.ValidKeyOffset).Unwrap();

		Assert.Equal(generated.PublicKeyString, loaded.PublicKeyString);
		Assert.Equal(generated.ClientUid, loaded.ClientUid);
		Assert.True(loaded.GetSecurityLevel() >= 8);
	}

	[Theory]
	[InlineData("")]
	[InlineData("not base64")]
	[InlineData("AAAA")]
	public void RejectsInvalidKey(string key)
	{
		Assert.False(IdentityData.FromAny(key).Ok);
	}

	[Fact]
	public void RejectsPublicOnlyKey()
	{
		var publicOnly = IdentityData.GenerateNewIdentity(0).PublicKeyString;

		Assert.False(IdentityData.FromAny(publicOnly).Ok);
	}

	private static void AssertMatches(RecordedIdentity recorded, IdentityData identity)
	{
		Assert.Equal(recorded.PublicKey, identity.PublicKeyString);
		Assert.Equal(recorded.Uid, identity.ClientUid.Value);
		Assert.Equal(recorded.PrivateOnly, identity.PrivateKeyString);
		Assert.Equal(recorded.PrivateAndPublic, identity.PublicAndPrivateKeyString);
		Assert.Equal(recorded.TsIdentity, identity.ToTsIdentity());
		Assert.Equal(recorded.KeyOffset, identity.ValidKeyOffset);
		Assert.Equal(recorded.SecurityLevel, identity.GetSecurityLevel());
	}

	public sealed record RecordedIdentity(
		string Name,
		string PrivateOnly,
		string PrivateAndPublic,
		string TsIdentity,
		string PublicKey,
		string Uid,
		ulong KeyOffset,
		int SecurityLevel)
	{
		public override string ToString() => Name;
	}
}
