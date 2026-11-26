using Fossegrim.Core.Media;

namespace Fossegrim.Core.Bots;

/// <summary>What all bots share.</summary>
internal sealed record BotDependencies(
	IBotEventSink Events,
	IBotErrorReport Errors,
	MediaSources Media,
	IAudioSourceFactory AudioSources,
	IChatTexts Texts,
	TimeProvider Time);
