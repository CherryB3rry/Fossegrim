namespace Fossegrim.Core.Bots;

/// <summary>The settings of a bot without its secrets.</summary>
/// <param name="Channel">Path or ID of the channel to join; <c>null</c> for the default channel of the server.</param>
/// <param name="ConnectOnStart">
/// Whether the bot connects when the server starts, if it was connected when the server stopped. Otherwise it waits for
/// someone to connect it.
/// </param>
public sealed record BotSettings(string ServerAddress, string Nickname, string? Channel, bool ConnectOnStart = true)
{
	// Limits of TeamSpeak.
	public const int MinNicknameLength = 3;
	public const int MaxNicknameLength = 30;

	public const int MaxServerAddressLength = 255;
	public const int MaxChannelLength = 1024;

	/// <summary>Whether both point to the same TeamSpeak server. Host names do not depend on case.</summary>
	internal bool IsSameServer(BotSettings other) =>
		string.Equals(ServerAddress, other.ServerAddress, StringComparison.OrdinalIgnoreCase);

	/// <summary>The settings as they are kept, or why they are refused.</summary>
	internal Result<BotSettings> Validated()
	{
		var address = ServerAddress.Trim();
		if (address.Length is 0 or > MaxServerAddressLength || address.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
			return Refusal.InvalidServerAddress;

		var nickname = Nickname.Trim();
		if (nickname.Length is < MinNicknameLength or > MaxNicknameLength || nickname.Any(char.IsControl))
			return Refusal.InvalidNickname;

		var channel = string.IsNullOrWhiteSpace(Channel) ? null : Channel.Trim();
		if (channel is not null && (channel.Length > MaxChannelLength || channel.Any(char.IsControl)))
			return Refusal.InvalidChannel;

		return this with { ServerAddress = address, Nickname = nickname, Channel = channel };
	}
}
