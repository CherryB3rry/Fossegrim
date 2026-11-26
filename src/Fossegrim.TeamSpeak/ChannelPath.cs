namespace Fossegrim.TeamSpeak;

/// <summary>
/// The form TeamSpeak servers take a channel in when a client connects: channel names from the top level down, separated
/// by <c>/</c> (written as <c>\/</c> in a name), or <c>/</c> and the ID of the channel.
/// </summary>
internal static class ChannelPath
{
	/// <param name="Parent">0 for a channel on the top level.</param>
	public sealed record Channel(ulong Id, ulong Parent, string Name);

	public static string Of(ulong channel) => $"/{channel}";

	/// <returns>The ID of the channel, or <c>null</c> when there is none at the path.</returns>
	public static ulong? Find(IReadOnlyCollection<Channel> channels, string path)
	{
		if (path.StartsWith('/'))
			return ulong.TryParse(path.AsSpan(1), out var id) && channels.Any(channel => channel.Id == id) ? id : null;

		ulong parent = 0;
		foreach (var name in Names(path))
		{
			// Names are unique among the channels of one parent.
			if (channels.FirstOrDefault(channel => channel.Parent == parent && channel.Name == name) is not { } found)
				return null;
			parent = found.Id;
		}
		return parent;
	}

	private static IEnumerable<string> Names(string path)
	{
		var name = new System.Text.StringBuilder();
		for (var i = 0; i < path.Length; i++)
		{
			if (path[i] == '\\' && i + 1 < path.Length && path[i + 1] == '/')
			{
				name.Append('/');
				i++;
			}
			else if (path[i] == '/')
			{
				yield return name.ToString();
				name.Clear();
			}
			else
				name.Append(path[i]);
		}
		yield return name.ToString();
	}
}
