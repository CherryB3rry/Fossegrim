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
	/// Creates what is missing. Secrets, logs, tools and database are made private on every start;
	/// an existing data directory keeps its permissions, because others may share it on purpose.
	/// </summary>
	public void Create()
	{
		if (!Directory.Exists(Path))
			CreatePrivateDirectory(Path);
		CreatePrivateDirectory(SecretsDirectory);
		CreatePrivateDirectory(LogsDirectory);
		CreatePrivateDirectory(ToolsDirectory);
		CreatePrivateFile(DatabaseFile);
	}

	private static void CreatePrivateDirectory(string path)
	{
		if (OperatingSystem.IsWindows())
		{
			Directory.CreateDirectory(path);
			RestrictToCurrentUser(new DirectoryInfo(path));
		}
		else
		{
			Directory.CreateDirectory(path, OwnerOnlyDirectory);
			File.SetUnixFileMode(path, OwnerOnlyDirectory);
		}
	}

	private static void CreatePrivateFile(string path)
	{
		if (OperatingSystem.IsWindows())
		{
			using (new FileStream(path, FileMode.OpenOrCreate)) { }
			RestrictToCurrentUser(new FileInfo(path));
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
	private static void RestrictToCurrentUser(DirectoryInfo directory)
	{
		var security = new DirectorySecurity();
		Restrict(security, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit);
		directory.SetAccessControl(security);
	}

	[SupportedOSPlatform("windows")]
	private static void RestrictToCurrentUser(FileInfo file)
	{
		var security = new FileSecurity();
		Restrict(security, InheritanceFlags.None);
		file.SetAccessControl(security);
	}

	/// <summary>
	/// Only the user of the server. For a Windows service also the administrators, as root on Linux, so that they can
	/// print pairing links for it: nobody can log in as the account of a service.
	/// </summary>
	[SupportedOSPlatform("windows")]
	private static void Restrict(FileSystemSecurity security, InheritanceFlags inheritance)
	{
		using var user = WindowsIdentity.GetCurrent();
		security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		security.AddAccessRule(new FileSystemAccessRule(
			user.User!, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
		if (WindowsServiceHelpers.IsWindowsService())
			security.AddAccessRule(new FileSystemAccessRule(
				new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
				FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
	}
}
