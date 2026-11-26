using Fossegrim.Core.Bots;
using TSLib;
using TSLib.Messages;

namespace Fossegrim.TeamSpeak.Tests;

/// <summary>What the errors and reasons that TeamSpeak servers were seen to send mean for the bot.</summary>
public sealed class TeamSpeakFailuresTests
{
	[Fact]
	public void WrongServerPasswordCannotBeFixedByTryingAgain()
	{
		var lost = TeamSpeakFailures.Refused(Error(TsErrorCode.server_invalid_password, "invalid server password"));

		Assert.Equal(new ConnectionEvent.Lost(ConnectionFailure.WrongServerPassword, "The server password is wrong."), lost);
	}

	[Fact]
	public void BanCannotBeFixedByTryingAgain()
	{
		var lost = TeamSpeakFailures.Refused(Error(TsErrorCode.connect_failed_banned, "connection failed, you are banned",
			"You are banned temporarily. Reason: \"spam\"\nTry again in 00:01:59"));

		Assert.Equal(
			new ConnectionEvent.Lost(ConnectionFailure.Banned,
				"The bot is banned from the server (You are banned temporarily. Reason: \"spam\" Try again in 00:01:59)."),
			lost);
	}

	[Fact]
	public void FloodBanEndsByItself()
	{
		var lost = TeamSpeakFailures.Refused(Error(TsErrorCode.connect_failed_banned, "connection failed, you are banned",
			"flood prevention, please try again later"));

		Assert.Equal(ConnectionFailure.Transient, lost.Failure);
		Assert.Equal("The server refuses the bot for a while because it connected too often.", lost.Reason);
	}

	[Theory]
	[InlineData("20", "The server needs an identity of security level 20.")]
	[InlineData("", "The security level of the identity is too low for the server.")]
	public void TooLowSecurityLevelCannotBeFixedByTryingAgain(string neededLevel, string reason)
	{
		var lost = TeamSpeakFailures.Refused(Error(TsErrorCode.client_could_not_validate_identity,
			"could not validate client identity", neededLevel));

		Assert.Equal(new ConnectionEvent.Lost(ConnectionFailure.SecurityLevelTooLow, reason), lost);
	}

	[Fact]
	public void OtherRefusalsAreTriedAgain()
	{
		var lost = TeamSpeakFailures.Refused(Error(TsErrorCode.server_maxclients_reached, "server maxclient reached"));

		Assert.Equal(new ConnectionEvent.Lost(ConnectionFailure.Transient, "server maxclient reached"), lost);
	}

	[Theory]
	[InlineData(Reason.KickedFromServer, null, null, ConnectionFailure.KickedFromServer, "The bot was kicked from the server.")]
	[InlineData(Reason.KickedFromServer, "Admin", "bye", ConnectionFailure.KickedFromServer, "Admin kicked the bot from the server: bye")]
	[InlineData(Reason.Banned, "Admin", "", ConnectionFailure.Banned, "Admin banned the bot from the server.")]
	[InlineData(Reason.Timeout, null, null, ConnectionFailure.Transient, "The server does not answer.")]
	[InlineData(Reason.ServerShutdown, null, "", ConnectionFailure.Transient, "The server was stopped.")]
	[InlineData(Reason.LeftServer, null, null, ConnectionFailure.Transient, "The server closed the connection.")]
	public void EndedConnection(Reason reason, string? invoker, string? message, ConnectionFailure failure, string text)
	{
		var lost = TeamSpeakFailures.Ended(new DisconnectEventArgs(reason), new TeamSpeakFailures.Departure(invoker, message));

		Assert.Equal(new ConnectionEvent.Lost(failure, text), lost);
	}

	[Fact]
	public void ErrorOfAnEndedConnectionCountsAsARefusal()
	{
		var lost = TeamSpeakFailures.Ended(
			new DisconnectEventArgs(Reason.LeftServer, Error(TsErrorCode.server_invalid_password, "invalid server password")),
			null);

		Assert.Equal(ConnectionFailure.WrongServerPassword, lost.Failure);
	}

	private static CommandError Error(TsErrorCode id, string message, string extra = "") =>
		new() { Id = id, Message = message, ExtraMessage = extra };
}
