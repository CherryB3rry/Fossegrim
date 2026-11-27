using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Fossegrim.Server.Configuration;
using Microsoft.Extensions.Hosting.WindowsServices;

namespace Fossegrim.Server.Storage;

/// <summary>The directory with everything the server keeps.</summary>
internal sealed class DataDirectory(ServerOptions options)
{
	private const UnixFileMode OwnerOnlyFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
	private const UnixFileMode OwnerOnlyDirectory = OwnerOnlyFile | UnixFileMode.UserExecute;

	public string Path { get; } = options.DataDirectory;

	public string DatabaseFile { get; } = System.IO.Path.Combine(options.DataDirectory, "fossegrim.db");

	public string SecretsDirectory { get; } = System.IO.Path.Combine(options.DataDirectory, "secrets");

	public string LogsDirectory { get; } = System.IO.Path.Combine(options.DataDirectory, "logs");

	/// <summary>The server's own copy of yt-dlp.</summary>
	public string ToolsDirectory { get; } = System.IO.Path.Combine(options.DataDirectory, "tools");

	/// <summary>
	/// What is made private on every start. For a Windows service the administrators may open all but the secrets, as
	/// root on Linux, so that they can print pairing links for it: nobody can log in as the account of a service. The
	/// secrets stay with the service alone; what pairing needs of them, the fingerprint of the certificate, is kept in the
	/// database.
	/// </summary>
	internal IReadOnlyList<PrivateEntry> PrivateEntries =>
	[
		new(SecretsDirectory, IsDirectory: true, Administrators: false),
		new(LogsDirectory, IsDirectory: true, Administrators: true),
		new(ToolsDirectory, IsDirectory: true, Administrators: true),
		new(DatabaseFile, IsDirectory: false, Administrators: true),
	];

	/// <summary>
	/// Creates what is missing and makes the <see cref="PrivateEntries"/> private. An existing data directory keeps its
	/// permissions, because others may share it on purpose.
	/// </summary>
	public void Create()
	{
		if (!Directory.Exists(Path))
			CreatePrivateDirectory(Path, administrators: true);
		foreach (var entry in PrivateEntries)
		{
			if (entry.IsDirectory)
				CreatePrivateDirectory(entry.Path, entry.Administrators);
			else
				CreatePrivateFile(entry.Path, entry.Administrators);
		}
	}

	private static void CreatePrivateDirectory(string path, bool administrators)
	{
		if (OperatingSystem.IsWindows())
		{
			Directory.CreateDirectory(path);
			RestrictToCurrentUser(new DirectoryInfo(path), administrators);
		}
		else
		{
			Directory.CreateDirectory(path, OwnerOnlyDirectory);
			File.SetUnixFileMode(path, OwnerOnlyDirectory);
		}
	}

	private static void CreatePrivateFile(string path, bool administrators)
	{
		if (OperatingSystem.IsWindows())
		{
			using (new FileStream(path, FileMode.OpenOrCreate)) { }
			RestrictToCurrentUser(new FileInfo(path), administrators);
		}
		else
		{
			using (new FileStream(path, new FileStreamOptions
			{
				Mode = FileMode.OpenOrCreate,
				Access = FileAccess.ReadWrite,
				UnixCreateMode = OwnerOnlyFile,
			})) { }
			File.SetUnixFileMode(path, OwnerOnlyFile);
		}
	}

	[SupportedOSPlatform("windows")]
	private static void RestrictToCurrentUser(DirectoryInfo directory, bool administrators)
	{
		var security = new DirectorySecurity();
		Restrict(security, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, administrators);
		directory.SetAccessControl(security);
	}

	[SupportedOSPlatform("windows")]
	private static void RestrictToCurrentUser(FileInfo file, bool administrators)
	{
		var security = new FileSecurity();
		Restrict(security, InheritanceFlags.None, administrators);
		file.SetAccessControl(security);
	}

	/// <summary>
	/// Only the user of the server, and for a Windows service the administrators where they may. Nothing is inherited
	/// from the directory above.
	/// </summary>
	[SupportedOSPlatform("windows")]
	private static void Restrict(FileSystemSecurity security, InheritanceFlags inheritance, bool administrators)
	{
		using var user = WindowsIdentity.GetCurrent();
		security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		security.AddAccessRule(new FileSystemAccessRule(
			user.User!, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
		if (administrators && WindowsServiceHelpers.IsWindowsService())
			security.AddAccessRule(new FileSystemAccessRule(
				new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
				FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
	}
}

/// <param name="Administrators">Whether the administrators may open it too, when the server runs as a Windows service.</param>
internal sealed record PrivateEntry(string Path, bool IsDirectory, bool Administrators);
