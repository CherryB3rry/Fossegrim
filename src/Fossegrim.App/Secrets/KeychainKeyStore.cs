using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Fossegrim.App.Secrets;

/// <summary>The login keychain of macOS, with one generic password per account.</summary>
[SupportedOSPlatform("macos")]
internal sealed unsafe partial class KeychainKeyStore : IKeyStore
{
	private const string Security = "/System/Library/Frameworks/Security.framework/Security";
	private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
	private const int ItemNotFound = -25300;
	private static readonly byte[] Service = Encoding.UTF8.GetBytes("Fossegrim");

	public void Write(string account, string secret)
	{
		var name = Encoding.UTF8.GetBytes(account);
		var data = Encoding.UTF8.GetBytes(secret);
		try
		{
			fixed (byte* service = Service)
			fixed (byte* user = name)
			fixed (byte* password = data)
			{
				void* item = null;
				var status = SecKeychainFindGenericPassword(null, (uint)Service.Length, service, (uint)name.Length, user,
					null, null, &item);
				if (status == 0)
				{
					try
					{
						Check(SecKeychainItemModifyAttributesAndData(item, null, (uint)data.Length, password), "store");
					}
					finally
					{
						CFRelease(item);
					}
				}
				else if (status == ItemNotFound)
					Check(SecKeychainAddGenericPassword(null, (uint)Service.Length, service, (uint)name.Length, user,
						(uint)data.Length, password, null), "store");
				else
					Check(status, "store");
			}
		}
		finally
		{
			Array.Clear(data);
		}
	}

	public string? Read(string account)
	{
		var name = Encoding.UTF8.GetBytes(account);
		fixed (byte* service = Service)
		fixed (byte* user = name)
		{
			uint length = 0;
			void* password = null;
			var status = SecKeychainFindGenericPassword(null, (uint)Service.Length, service, (uint)name.Length, user,
				&length, &password, null);
			if (status == ItemNotFound)
				return null;
			Check(status, "read");
			try
			{
				return Encoding.UTF8.GetString((byte*)password, (int)length);
			}
			finally
			{
				SecKeychainItemFreeContent(null, password);
			}
		}
	}

	public void Delete(string account)
	{
		var name = Encoding.UTF8.GetBytes(account);
		fixed (byte* service = Service)
		fixed (byte* user = name)
		{
			void* item = null;
			var status = SecKeychainFindGenericPassword(null, (uint)Service.Length, service, (uint)name.Length, user,
				null, null, &item);
			if (status == ItemNotFound)
				return;
			Check(status, "delete");
			try
			{
				Check(SecKeychainItemDelete(item), "delete");
			}
			finally
			{
				CFRelease(item);
			}
		}
	}

	private static void Check(int status, string what)
	{
		if (status != 0)
			throw new KeyStoreUnavailableException($"The keychain could not {what} the token (status {status}).");
	}

	[LibraryImport(Security)]
	private static partial int SecKeychainAddGenericPassword(void* keychain, uint serviceLength, byte* service,
		uint accountLength, byte* account, uint passwordLength, byte* password, void** item);

	[LibraryImport(Security)]
	private static partial int SecKeychainFindGenericPassword(void* keychains, uint serviceLength, byte* service,
		uint accountLength, byte* account, uint* passwordLength, void** password, void** item);

	[LibraryImport(Security)]
	private static partial int SecKeychainItemModifyAttributesAndData(void* item, void* attributes, uint length, byte* data);

	[LibraryImport(Security)]
	private static partial int SecKeychainItemDelete(void* item);

	[LibraryImport(Security)]
	private static partial int SecKeychainItemFreeContent(void* attributes, void* data);

	[LibraryImport(CoreFoundation)]
	private static partial void CFRelease(void* item);
}
