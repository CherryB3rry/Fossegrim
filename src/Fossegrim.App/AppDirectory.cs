namespace Fossegrim.App;

/// <summary>Where the app keeps what it remembers. Not the data directory of the server, which may run on the same machine.</summary>
internal static class AppDirectory
{
	public static string OfThisUser()
	{
		var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		if (OperatingSystem.IsWindows())
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Fossegrim");
		if (OperatingSystem.IsMacOS())
			return Path.Combine(home, "Library", "Application Support", "Fossegrim App");
		var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
		return Path.Combine(string.IsNullOrEmpty(config) || !Path.IsPathFullyQualified(config) ? Path.Combine(home, ".config") : config,
			"fossegrim");
	}
}
