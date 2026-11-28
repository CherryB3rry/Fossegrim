namespace Fossegrim.App.Desktop;

/// <summary>Whether the operating system starts the server when this user logs in.</summary>
public interface IAutostart
{
	bool IsOn { get; }

	/// <exception cref="AutostartException"/>
	void TurnOn();

	/// <exception cref="AutostartException"/>
	void TurnOff();
}

/// <summary>
/// The autostart could not be changed. The message says why in the language of the app; what the operating system said
/// is quoted as it said it.
/// </summary>
public sealed class AutostartException(string message, Exception? inner = null) : Exception(message, inner);
