using Fossegrim.App.Secrets;

namespace Fossegrim.App;

/// <summary>What the app needs from the machine it runs on.</summary>
/// <param name="Directory">Where the app keeps what it remembers, except the token.</param>
/// <param name="KeyStore">The key store of the operating system; <c>null</c> when the machine has none.</param>
/// <param name="PrivateFileFallback">
/// Whether the token goes into a file only the user can read when there is no key store. Only on Linux.
/// </param>
/// <param name="DeviceName">The name the server shows for this device.</param>
/// <param name="ReconnectDelay">How long to wait before the given attempt to reach the server again, counted from 0.</param>
public sealed record AppEnvironment(
	string Directory,
	IKeyStore? KeyStore,
	bool PrivateFileFallback,
	IUiThread Ui,
	string DeviceName,
	Func<int, TimeSpan> ReconnectDelay)
{
	/// <summary>The clock by which what moves on its own moves, such as the progress of the current track.</summary>
	public TimeProvider Time { get; init; } = TimeProvider.System;

	/// <summary>How the app runs its own server on this machine; <c>null</c> when it has none with it.</summary>
	public Desktop.DesktopEnvironment? Desktop { get; init; }

	/// <summary>
	/// The language the system is set to, which the app follows unless the user chooses another one; <c>null</c> for
	/// the one of the operating system.
	/// </summary>
	public System.Globalization.CultureInfo? SystemLanguage { get; init; }
}
