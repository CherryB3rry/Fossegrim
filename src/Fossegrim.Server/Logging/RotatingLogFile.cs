using System.Text;

namespace Fossegrim.Server.Logging;

/// <summary>
/// <c>fossegrim.log</c> and the full files before it, <c>fossegrim.1.log</c> as the newest of them.
/// When the file is full, it gets the next number and the oldest file is deleted.
/// </summary>
internal sealed class RotatingLogFile(string directory, long maxFileSize, int maxFiles) : IDisposable
{
	private FileStream? stream;

	/// <summary>Never fails: a log that cannot be written must not stop the server. The next entry tries again.</summary>
	public void Write(string entry)
	{
		var bytes = Encoding.UTF8.GetBytes(entry);
		try
		{
			stream ??= Open();
			if (stream.Length > 0 && stream.Length + bytes.Length > maxFileSize)
				Rotate();
			stream.Write(bytes);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			Close();
		}
	}

	public void Flush()
	{
		try
		{
			stream?.Flush();
		}
		catch (IOException)
		{
			Close();
		}
	}

	public void Dispose() => Close();

	private void Rotate()
	{
		Close();
		for (var number = maxFiles - 1; number > 0; number--)
		{
			if (File.Exists(PathOf(number - 1)))
				File.Move(PathOf(number - 1), PathOf(number), overwrite: true);
		}
		stream = Open();
	}

	private FileStream Open()
	{
		var options = new FileStreamOptions
		{
			Mode = FileMode.Append,
			Access = FileAccess.Write,
			// Others may read the log while it is written, and move it away.
			Share = FileShare.ReadWrite | FileShare.Delete,
		};
		// On Windows the file inherits the permissions of the directory.
		if (!OperatingSystem.IsWindows())
			options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		return new FileStream(PathOf(0), options);
	}

	private void Close()
	{
		try
		{
			stream?.Dispose();
		}
		catch (IOException)
		{
			// What could not be written is lost.
		}
		stream = null;
	}

	private string PathOf(int number) => Path.Combine(directory, number == 0 ? "fossegrim.log" : $"fossegrim.{number}.log");
}
