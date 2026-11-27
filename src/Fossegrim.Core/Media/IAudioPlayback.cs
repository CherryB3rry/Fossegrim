namespace Fossegrim.Core.Media;

/// <summary>
/// Port: the audio pipeline of one bot. It reads the current source on its own thread and sends what it reads;
/// the bot only says which source plays. No member blocks its caller, except that replacing or stopping a source waits for
/// a read of it that is under way; disposing the source ends such a read.
/// </summary>
public interface IAudioPlayback
{
	/// <summary>Raised on any thread, about a source given to <see cref="Play"/>, never after it was replaced or stopped.</summary>
	event Action<PlaybackEvent> Changed;

	/// <summary>Plays the source instead of the one before, which is disposed. The source belongs to the playback from now on.</summary>
	void Play(IAudioSource source);

	/// <summary>Disposes the current source, if there is one, and sends nothing more. The source is not read afterwards.</summary>
	void Stop();

	/// <summary>How loud the sources play, from 0 to 100 as users choose it. Stays for every source.</summary>
	int Volume { set; }

	/// <summary>Whether the current source waits where it is instead of being sent. Each source starts unpaused.</summary>
	bool Paused { set; }
}

public abstract record PlaybackEvent(IAudioSource Source)
{
	/// <summary>The first audio of the source was sent.</summary>
	public sealed record Started(IAudioSource Source) : PlaybackEvent(Source);

	/// <summary>Raised about once per second while the source plays.</summary>
	/// <param name="Played">How much of the source was sent so far.</param>
	public sealed record Progressed(IAudioSource Source, TimeSpan Played) : PlaybackEvent(Source);

	/// <summary>The source has nothing more to play. It is disposed already.</summary>
	public sealed record Ended(IAudioSource Source, TrackEndReason Reason) : PlaybackEvent(Source);
}

public enum TrackEndReason
{
	Finished,

	/// <summary>The stream broke off before its end.</summary>
	Error,
}
