namespace Fossegrim.Media.Tools;

/// <summary>Finds programs the way a shell would, on the search path of the server.</summary>
public interface ISearchPath
{
	/// <returns>The full path of the program, or <c>null</c> when it is not there.</returns>
	string? Find(string program);
}

/// <summary>The directories in <c>PATH</c>, in order. On Windows a program is looked for with <c>.exe</c> first.</summary>
public sealed class SystemSearchPath : ISearchPath
{
	public string? Find(string program)
	{
		string[] names = OperatingSystem.IsWindows() ? [program + ".exe", program] : [program];
		var directories = (Environment.GetEnvironmentVariable("PATH") ?? "")
			.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		return directories
			.Where(Path.IsPathFullyQualified)
			.SelectMany(directory => names.Select(name => Path.Combine(directory, name)))
			.FirstOrDefault(File.Exists);
	}
}
