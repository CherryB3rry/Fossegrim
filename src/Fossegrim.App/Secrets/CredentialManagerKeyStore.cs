using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Fossegrim.App.Secrets;

/// <summary>The Credential Manager of Windows, with one generic credential per account.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class CredentialManagerKeyStore : IKeyStore
{
	private const uint Generic = 1;
	private const uint PersistLocalMachine = 2;
	private const int NotFound = 1168;

	public void Write(string account, string secret)
	{
		var blob = Encoding.UTF8.GetBytes(secret);
		try
		{
			fixed (char* target = Target(account))
			fixed (char* user = account)
			fixed (byte* data = blob)
			{
				var credential = new Credential
				{
					Type = Generic,
					TargetName = target,
					CredentialBlobSize = (uint)blob.Length,
					CredentialBlob = data,
					Persist = PersistLocalMachine,
					UserName = user,
				};
				if (!CredWriteW(&credential, 0))
					throw Unavailable("store");
			}
		}
		finally
		{
			Array.Clear(blob);
		}
	}

	public string? Read(string account)
	{
		if (!CredReadW(Target(account), Generic, 0, out var found))
			return Marshal.GetLastPInvokeError() == NotFound ? null : throw Unavailable("read");
		try
		{
			return Encoding.UTF8.GetString(found->CredentialBlob, (int)found->CredentialBlobSize);
		}
		finally
		{
			CredFree(found);
		}
	}

	public void Delete(string account)
	{
		if (!CredDeleteW(Target(account), Generic, 0) && Marshal.GetLastPInvokeError() != NotFound)
			throw Unavailable("delete");
	}

	private static string Target(string account) => $"Fossegrim/{account}";

	private static KeyStoreUnavailableException Unavailable(string what) =>
		new($"The Credential Manager could not {what} the token (error {Marshal.GetLastPInvokeError()}).");

	[StructLayout(LayoutKind.Sequential)]
	private struct Credential
	{
		public uint Flags;
		public uint Type;
		public char* TargetName;
		public char* Comment;
		public long LastWritten;
		public uint CredentialBlobSize;
		public byte* CredentialBlob;
		public uint Persist;
		public uint AttributeCount;
		public void* Attributes;
		public char* TargetAlias;
		public char* UserName;
	}

	[LibraryImport("advapi32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool CredWriteW(Credential* credential, uint flags);

	[LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool CredReadW(string target, uint type, uint flags, out Credential* credential);

	[LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool CredDeleteW(string target, uint type, uint flags);

	[LibraryImport("advapi32.dll")]
	private static partial void CredFree(void* buffer);
}
