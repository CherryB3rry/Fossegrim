namespace Fossegrim.Core.Bots;

/// <summary>Port: tells those who follow a bot what has changed.</summary>
public interface IBotEventSink
{
	/// <summary>
	/// Called by the loop of the bot, in the order of the changes. Must neither block nor throw, and must not
	/// hand the event to anyone whose role is below <see cref="BotEvent.Audience"/>.
	/// </summary>
	void Publish(BotEvent change);
}
