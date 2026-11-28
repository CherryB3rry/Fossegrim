using Fossegrim.App.Desktop;

namespace Fossegrim.App.Tests;

/// <summary>The autostart of the operating system, which this machine never sees.</summary>
internal sealed class FakeAutostart : IAutostart
{
	public bool IsOn { get; private set; }

	/// <summary>Whether turning it on or off fails, as with a broken service manager.</summary>
	public bool Broken { get; set; }

	public void TurnOn()
	{
		if (Broken)
			throw new AutostartException("systemctl failed");
		IsOn = true;
	}

	public void TurnOff()
	{
		if (Broken)
			throw new AutostartException("systemctl failed");
		IsOn = false;
	}
}
