namespace Fossegrim.Release;

/// <summary>
/// fossegrim-release [--runtime &lt;rid&gt;]... [--output &lt;directory&gt;]: without --runtime, every platform of the
/// release is built. The packages go to dist in the repository, or to --output.
/// </summary>
internal static class CommandLine
{
	public const string Usage = "Usage: fossegrim-release [--runtime <rid>]... [--output <directory>]";

	/// <param name="currentDirectory">Somewhere in the repository; a relative --output starts here.</param>
	/// <exception cref="ArgumentException">The arguments are wrong, or the directory is not in the repository.</exception>
	public static ReleaseOptions Parse(IReadOnlyList<string> arguments, string currentDirectory)
	{
		var repository = RepositoryOf(currentDirectory);
		var platforms = new List<Platform>();
		var output = Path.Combine(repository, "dist");
		for (var i = 0; i < arguments.Count; i++)
		{
			switch (arguments[i])
			{
			case "--runtime":
				platforms.Add(Platform.Of(ValueAfter(arguments, ref i)));
				break;
			case "--output":
				output = Path.GetFullPath(ValueAfter(arguments, ref i), currentDirectory);
				break;
			default:
				throw new ArgumentException($"Unknown argument: {arguments[i]}");
			}
		}
		return new ReleaseOptions(repository, output, Path.Combine(repository, "publish", "release"),
			platforms.Count == 0 ? Platform.All : platforms);
	}

	private static string ValueAfter(IReadOnlyList<string> arguments, ref int i) =>
		++i < arguments.Count ? arguments[i] : throw new ArgumentException($"{arguments[i - 1]} needs a value.");

	private static string RepositoryOf(string directory)
	{
		for (var candidate = new DirectoryInfo(directory); candidate is not null; candidate = candidate.Parent)
		{
			if (File.Exists(Path.Combine(candidate.FullName, "Fossegrim.slnx")))
				return candidate.FullName;
		}
		throw new ArgumentException($"{directory} is not in the Fossegrim repository.");
	}
}
