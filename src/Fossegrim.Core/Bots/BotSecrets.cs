namespace Fossegrim.Core.Bots;

/// <summary>The secrets of a bot; <c>null</c> means not set.</summary>
public sealed record BotSecrets(Secret? Identity, Secret? ServerPassword, Secret? ChannelPassword)
{
	internal BotSecrets With(PasswordChanges changes) => this with
	{
		ServerPassword = Change(ServerPassword, changes.ServerPassword),
		ChannelPassword = Change(ChannelPassword, changes.ChannelPassword),
	};

	private static Secret? Change(Secret? current, Secret? change) => change switch
	{
		null => current,
		{ IsEmpty: true } => null,
		_ => change,
	};
}

/// <summary>Passwords to set. <c>null</c> keeps the current one, an empty one removes it.</summary>
public sealed record PasswordChanges(Secret? ServerPassword, Secret? ChannelPassword)
{
	public const int MaxLength = 255;

	internal bool AreValid => IsValid(ServerPassword) && IsValid(ChannelPassword);

	private static bool IsValid(Secret? password) => password is null || password.Reveal().Length <= MaxLength;
}
