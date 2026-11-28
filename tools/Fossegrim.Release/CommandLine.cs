namespace Fossegrim.Release;

/// <summary>
/// fossegrim-release [--runtime &lt;rid&gt;]... [--output &lt;directory&gt;]: without --runtime, every platform of the
/// release is built. The packages go to dist in the repository, or to --output.
/// </summary>
internal static class CommandLine
{
	/// <summary>The platforms of a release.</summary>
	public static readonly string[] Runtimes = ["linux-x64", "linux-arm64", "win-x64", "osx-x64", "osx-arm64"];

	public const string Usage = "Usage: fossegrim-release [--runtime <rid>]... [--output <directory>]";

	/// <param name="currentDirectory">Somewhere in the repository; a relative --output starts here.</param>
	/// <exception cref="ArgumentException">The arguments are wrong, or the directory is not in the repository.</exception>
	public static ReleaseOptions Parse(IReadOnlyList<string> arguments, string currentDirectory)
	{
		var repository = RepositoryOf(currentDirectory);
		var runtimes = new List<string>();
		var output = Path.Combine(repository, "dist");
		for (var i = 0; i < arguments.Count; i++)
		{
			switch (arguments[i])
			{
			case "--runtime":
				var runtime = ValueAfter(arguments, ref i);
				if (!Runtimes.Contains(runtime))
					throw new ArgumentException($"A release has no platform {runtime}; it has {string.Join(", ", Runtimes)}.");
				runtimes.Add(runtime);
				break;
			case "--output":
				output = Path.GetFullPath(ValueAfter(arguments, ref i), currentDirectory);
				break;
			default:
				throw new ArgumentException($"Unknown argument: {arguments[i]}");
			}
		}
		return new ReleaseOptions(repository, output, Path.Combine(repository, "publish", "release"),
			runtimes.Count == 0 ? Runtimes : runtimes);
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
