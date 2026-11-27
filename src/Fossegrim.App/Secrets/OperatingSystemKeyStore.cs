namespace Fossegrim.App.Secrets;

internal static class OperatingSystemKeyStore
{
	/// <summary>The key store of this operating system; <c>null</c> on one without a supported key store.</summary>
	public static IKeyStore? OfThisMachine()
	{
		if (OperatingSystem.IsWindows())
			return new CredentialManagerKeyStore();
		if (OperatingSystem.IsMacOS())
			return new KeychainKeyStore();
		if (OperatingSystem.IsLinux())
			return new SecretServiceKeyStore();
		return null;
	}

	/// <summary>Only a Linux desktop may lack a key store; there the token goes into a private file instead.</summary>
	public static bool AllowsPrivateFile => OperatingSystem.IsLinux();
}
