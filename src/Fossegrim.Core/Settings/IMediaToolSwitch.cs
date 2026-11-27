namespace Fossegrim.Core.Settings;

/// <summary>Port: tells the tool checks which yt-dlp and JavaScript runtime to use.</summary>
public interface IMediaToolSwitch
{
	void Use(ToolSettings settings);
}
