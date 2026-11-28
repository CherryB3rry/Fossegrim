namespace Fossegrim.App.Bots;

/// <summary>How the app is connected to its server.</summary>
internal enum LinkState
{
	Connecting,

	/// <summary>The state is loaded and events arrive.</summary>
	Live,

	/// <summary>The connection was lost; what is shown may be old.</summary>
	Reconnecting,

	/// <summary>The server presented another certificate than when paired. The app does not try again on its own.</summary>
	CertificateRefused,

	/// <summary>The server refused the token: this device is no longer paired with it.</summary>
	TokenRefused,
}
