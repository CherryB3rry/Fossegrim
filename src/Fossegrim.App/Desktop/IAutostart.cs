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

/// <summary>The autostart could not be changed; the message says why, in English.</summary>
public sealed class AutostartException(string message, Exception? inner = null) : Exception(message, inner);
