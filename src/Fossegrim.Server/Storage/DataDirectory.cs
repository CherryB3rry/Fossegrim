using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Fossegrim.Server.Configuration;

namespace Fossegrim.Server.Storage;

/// <summary>The directory with everything the server keeps.</summary>
internal sealed class DataDirectory(ServerOptions options)
{
	private const UnixFileMode OwnerOnlyFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
	private const UnixFileMode OwnerOnlyDirectory = OwnerOnlyFile | UnixFileMode.UserExecute;

	public string Path { get; } = options.DataDirectory;

	public string DatabaseFile { get; } = System.IO.Path.Combine(options.DataDirectory, "fossegrim.db");

	public string SecretsDirectory { get; } = System.IO.Path.Combine(options.DataDirectory, "secrets");

	/// <summary>
	/// Creates what is missing. Secrets and database are made private on every start;
	/// an existing data directory keeps its permissions, because others may share it on purpose.
	/// </summary>
	public void Create()
	{
		if (!Directory.Exists(Path))
			CreatePrivateDirectory(Path);
		CreatePrivateDirectory(SecretsDirectory);
		CreatePrivateFile(DatabaseFile);
	}

	/// <summary>Returns <c>null</c> when there is no such secret.</summary>
	public string? ReadSecret(string name)
	{
		var path = System.IO.Path.Combine(SecretsDirectory, name);
		return File.Exists(path) ? File.ReadAllText(path) : null;
	}

	/// <summary>Replaces the secret completely or not at all.</summary>
	public void WriteSecret(string name, string value)
	{
		var path = System.IO.Path.Combine(SecretsDirectory, name);
		var temporary = path + ".new";
		// A leftover of an interrupted write could have other permissions.
		File.Delete(temporary);
		CreatePrivateFile(temporary);
		File.WriteAllText(temporary, value);
		File.Move(temporary, path, overwrite: true);
	}

	public void RemoveSecret(string name) => File.Delete(System.IO.Path.Combine(SecretsDirectory, name));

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

	[SupportedOSPlatform("windows")]
	private static void Restrict(FileSystemSecurity security, InheritanceFlags inheritance)
	{
		using var user = WindowsIdentity.GetCurrent();
		security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		security.AddAccessRule(new FileSystemAccessRule(
			user.User!, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
	}
}
