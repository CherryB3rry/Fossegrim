namespace Fossegrim.App.Desktop;

/// <summary>
/// The data directory of the server that the app runs for this user: the default of the server program, given to it
/// explicitly, so that the app knows where the server writes the pairing link.
/// </summary>
internal static class LocalServerDirectory
{
	public static string OfThisUser()
	{
		var parent = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
			Environment.SpecialFolderOption.DoNotVerify);
		return Path.Combine(parent, OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? "Fossegrim" : "fossegrim");
	}
}
