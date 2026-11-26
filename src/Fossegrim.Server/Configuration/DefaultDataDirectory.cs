using System.Runtime.InteropServices;
using Microsoft.Extensions.Hosting.WindowsServices;

namespace Fossegrim.Server.Configuration;

/// <summary>What the default data directory depends on.</summary>
/// <param name="StateDirectory">Set by systemd for a service with <c>StateDirectory=</c>, for example <c>/var/lib/fossegrim</c>.</param>
internal sealed record HostSystem(
	OSPlatform Platform,
	bool IsWindowsService,
	string? StateDirectory,
	string LocalApplicationData,
	string CommonApplicationData);

/// <summary>The data directory each operating system's conventions ask for.</summary>
internal static class DefaultDataDirectory
{
	public static string? Current() => For(new HostSystem(
		OperatingSystem.IsWindows() ? OSPlatform.Windows : OperatingSystem.IsMacOS() ? OSPlatform.OSX : OSPlatform.Linux,
		WindowsServiceHelpers.IsWindowsService(),
		Environment.GetEnvironmentVariable("STATE_DIRECTORY"),
		Folder(Environment.SpecialFolder.LocalApplicationData),
		Folder(Environment.SpecialFolder.CommonApplicationData)));

	/// <summary>For a service of the operating system that this process runs on.</summary>
	public static string? ForService() =>
		OperatingSystem.IsWindows() ? Path.Combine(Folder(Environment.SpecialFolder.CommonApplicationData), "Fossegrim")
		: OperatingSystem.IsLinux() ? "/var/lib/fossegrim"
		: null;

	public static string? For(HostSystem system)
	{
		if (system.Platform == OSPlatform.Linux && system.StateDirectory is { Length: > 0 } stateDirectory)
			return stateDirectory.Split(':')[0];

		var parent = system.IsWindowsService ? system.CommonApplicationData : system.LocalApplicationData;
		if (parent.Length == 0)
			return null;
		return Path.Combine(parent, system.Platform == OSPlatform.Linux ? "fossegrim" : "Fossegrim");
	}

	// The folder may not exist yet on a fresh system.
	private static string Folder(Environment.SpecialFolder folder) =>
		Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
}
