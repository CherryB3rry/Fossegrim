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
/// <param name="Desktop">How the app runs its own server on this machine; <c>null</c> when it has none with it.</param>
public sealed record AppEnvironment(
	string Directory,
	IKeyStore? KeyStore,
	bool PrivateFileFallback,
	IUiThread Ui,
	string DeviceName,
	Func<int, TimeSpan> ReconnectDelay,
	Desktop.DesktopEnvironment? Desktop = null);
