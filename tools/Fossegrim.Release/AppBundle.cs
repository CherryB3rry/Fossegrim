using System.Security;

namespace Fossegrim.Release;

/// <summary>
/// The app for macOS is an app bundle, Fossegrim.app, so that it starts from the Finder without a terminal. The
/// published app sits in Contents/MacOS, with the server in its folder server as on the other systems.
/// </summary>
internal static class AppBundle
{
	/// <param name="version">The version of the release; macOS takes only its numbers, without a suffix such as -beta.</param>
	public static string InfoPlist(string version)
	{
		var numbers = SecurityElement.Escape(version.Split('-', '+')[0]);
		return $"""
			<?xml version="1.0" encoding="UTF-8"?>
			<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
			<plist version="1.0">
			<dict>
				<key>CFBundleName</key>
				<string>Fossegrim</string>
				<key>CFBundleDisplayName</key>
				<string>Fossegrim</string>
				<key>CFBundleIdentifier</key>
				<string>fossegrim.app</string>
				<key>CFBundleExecutable</key>
				<string>fossegrim</string>
				<key>CFBundlePackageType</key>
				<string>APPL</string>
				<key>CFBundleInfoDictionaryVersion</key>
				<string>6.0</string>
				<key>CFBundleShortVersionString</key>
				<string>{numbers}</string>
				<key>CFBundleVersion</key>
				<string>{numbers}</string>
				<key>LSApplicationCategoryType</key>
				<string>public.app-category.music</string>
				<key>NSHighResolutionCapable</key>
				<true/>
			</dict>
			</plist>

			""";
	}
}
