using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Fossegrim.App.Secrets;

/// <summary>
/// The Secret Service of a Linux desktop (GNOME Keyring, KWallet, KeePassXC and others), through libsecret.
/// libsecret asks the user to unlock the key store when it is locked.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed unsafe partial class SecretServiceKeyStore : IKeyStore
{
	private const string LibSecret = "libsecret-1.so.0";
	private const string GLib = "libglib-2.0.so.0";
	private const string SchemaName = "net.fossegrim.App.DeviceToken";
	private const string AccountAttribute = "account";

	public void Write(string account, string secret) => Call(account, (schema, attributes, error) =>
	{
		using var label = new Utf8($"Fossegrim device token ({account})");
		using var password = new Utf8(secret);
		secret_password_storev_sync(schema, attributes, null, label.Pointer, password.Pointer, null, error);
		return 0;
	});

	public string? Read(string account)
	{
		string? found = null;
		Call(account, (schema, attributes, error) =>
		{
			var password = secret_password_lookupv_sync(schema, attributes, null, error);
			if (password is not null)
			{
				found = Marshal.PtrToStringUTF8((nint)password);
				secret_password_free(password);
			}
			return 0;
		});
		return found;
	}

	public void Delete(string account) => Call(account, (schema, attributes, error) =>
	{
		secret_password_clearv_sync(schema, attributes, null, error);
		return 0;
	});

	private delegate int Operation(void* schema, void* attributes, GError** error);

	/// <summary>Runs one call of libsecret with the schema and the attributes of the account.</summary>
	private static void Call(string account, Operation operation)
	{
		try
		{
			using var schema = new Schema();
			using var key = new Utf8(AccountAttribute);
			using var value = new Utf8(account);
			var attributes = g_hash_table_new(GLibExport("g_str_hash"), GLibExport("g_str_equal"));
			try
			{
				g_hash_table_insert(attributes, key.Pointer, value.Pointer);
				GError* error = null;
				operation(schema.Pointer, attributes, &error);
				if (error is not null)
				{
					var message = Marshal.PtrToStringUTF8((nint)error->Message) ?? "unknown error";
					g_error_free(error);
					throw new KeyStoreUnavailableException($"The Secret Service did not answer: {message}");
				}
			}
			finally
			{
				g_hash_table_unref(attributes);
			}
		}
		catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
		{
			throw new KeyStoreUnavailableException("libsecret is not installed.", e);
		}
	}

	private static void* GLibExport(string name) => (void*)NativeLibrary.GetExport(NativeLibrary.Load(GLib), name);

	/// <summary>
	/// <c>SecretSchema</c>: name, flags, 32 attributes of name and type, then reserved fields. Zeroed, so that the
	/// attribute after the last one ends the list.
	/// </summary>
	private sealed class Schema : IDisposable
	{
		private const int MaxAttributes = 32;
		private static readonly int AttributeSize = 2 * IntPtr.Size;
		private static readonly int Size = 2 * IntPtr.Size + MaxAttributes * AttributeSize + IntPtr.Size + 7 * IntPtr.Size;

		private readonly Utf8 name = new(SchemaName);
		private readonly Utf8 attribute = new(AccountAttribute);

		public Schema()
		{
			Pointer = NativeMemory.AllocZeroed((nuint)Size);
			var bytes = (byte*)Pointer;
			*(nint*)bytes = (nint)name.Pointer;
			// Flags 0: SECRET_SCHEMA_NONE. The first attribute is a string (type 0).
			*(nint*)(bytes + 2 * IntPtr.Size) = (nint)attribute.Pointer;
		}

		public void* Pointer { get; }

		public void Dispose()
		{
			NativeMemory.Free(Pointer);
			name.Dispose();
			attribute.Dispose();
		}
	}

	private sealed class Utf8(string text) : IDisposable
	{
		public byte* Pointer { get; } = (byte*)Marshal.StringToCoTaskMemUTF8(text);

		public void Dispose()
		{
			// Secrets do not stay behind in freed memory.
			NativeMemory.Clear(Pointer, (nuint)System.Text.Encoding.UTF8.GetByteCount(text));
			Marshal.FreeCoTaskMem((nint)Pointer);
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct GError
	{
		public uint Domain;
		public int Code;
		public byte* Message;
	}

	[LibraryImport(LibSecret)]
	private static partial int secret_password_storev_sync(void* schema, void* attributes, byte* collection, byte* label,
		byte* password, void* cancellable, GError** error);

	[LibraryImport(LibSecret)]
	private static partial byte* secret_password_lookupv_sync(void* schema, void* attributes, void* cancellable, GError** error);

	[LibraryImport(LibSecret)]
	private static partial int secret_password_clearv_sync(void* schema, void* attributes, void* cancellable, GError** error);

	[LibraryImport(LibSecret)]
	private static partial void secret_password_free(byte* password);

	[LibraryImport(GLib)]
	private static partial void* g_hash_table_new(void* hash, void* equal);

	[LibraryImport(GLib)]
	private static partial int g_hash_table_insert(void* table, void* key, void* value);

	[LibraryImport(GLib)]
	private static partial void g_hash_table_unref(void* table);

	[LibraryImport(GLib)]
	private static partial void g_error_free(GError* error);
}
