namespace Fossegrim.Core.Settings;

/// <summary>Port: tells the tool checks which yt-dlp and JavaScript runtime to use.</summary>
public interface IMediaToolSwitch
{
	/// <summary>Checks the tools again with these settings, unless they are the ones in use.</summary>
	void ApplySettings(ToolSettings settings);

	/// <summary>Checks the tools now, with the settings in use, for example after one was installed.</summary>
	Task CheckAsync(CancellationToken cancellationToken);
}
