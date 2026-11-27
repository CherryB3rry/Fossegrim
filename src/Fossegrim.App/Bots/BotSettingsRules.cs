using Fossegrim.App.Texts;

namespace Fossegrim.App.Bots;

/// <summary>The rules the server has for the settings of a bot, so that the app can tell before it sends them.</summary>
internal static class BotSettingsRules
{
	public const int MinNicknameLength = 3;
	public const int MaxNicknameLength = 30;
	public const int MaxServerAddressLength = 255;

	/// <summary>What is wrong with the address or the nickname; <c>null</c> when nothing is.</summary>
	public static string? Problem(string serverAddress, string nickname)
	{
		var address = serverAddress.Trim();
		if (address.Length is 0 or > MaxServerAddressLength || address.Any(char.IsWhiteSpace))
			return AppTexts.SettingsInvalidAddress;
		if (nickname.Trim().Length is < MinNicknameLength or > MaxNicknameLength)
			return string.Format(AppTexts.Culture, AppTexts.SettingsInvalidNickname, MinNicknameLength, MaxNicknameLength);
		return null;
	}

	/// <summary>What is wrong with an identity to import before the server sees it; <c>null</c> when nothing is.</summary>
	/// <param name="keyOffset">Empty for an identity that contains its offset.</param>
	public static string? IdentityProblem(string identity, string keyOffset, out ulong offset)
	{
		offset = 0;
		if (identity.Trim().Length == 0)
			return AppTexts.SettingsIdentityEmpty;
		if (keyOffset.Trim().Length > 0 && !ulong.TryParse(keyOffset.Trim(), out offset))
			return AppTexts.SettingsInvalidKeyOffset;
		return null;
	}
}
