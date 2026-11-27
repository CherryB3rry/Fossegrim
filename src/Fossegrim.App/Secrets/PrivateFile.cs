namespace Fossegrim.App.Secrets;

/// <summary>A file that only the current user can read, from the moment it exists.</summary>
internal static class PrivateFile
{
	public static void Write(string path, string content)
	{
		var directory = Path.GetDirectoryName(path)!;
		if (OperatingSystem.IsWindows())
			Directory.CreateDirectory(directory);
		else
			Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

		// Written next to it and moved, so that a crash leaves the old content or the new one.
		var temporary = path + ".new";
		File.Delete(temporary);
		var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
		if (!OperatingSystem.IsWindows())
			options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		using (var stream = new FileStream(temporary, options))
		using (var writer = new StreamWriter(stream))
			writer.Write(content);
		File.Move(temporary, path, overwrite: true);
	}
}
