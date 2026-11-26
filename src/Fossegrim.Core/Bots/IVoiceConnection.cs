namespace Fossegrim.Core.Bots;

/// <summary>Port: creates the voice connection of a new bot.</summary>
public interface IVoiceConnectionFactory
{
	IVoiceConnection Create();
}

/// <summary>
/// Port: the connection of one bot to a voice server. It is used by one caller at a time and can connect again and again.
/// No method blocks its caller.
/// </summary>
public interface IVoiceConnection
{
	/// <summary>
	/// Something happened to the connection that nobody asked for. Raised on any thread,
	/// but not before <see cref="ConnectAsync"/> was called and not after <see cref="DisconnectAsync"/> has completed.
	/// </summary>
	event Action<ConnectionEvent> ConnectionChanged;

	/// <summary>
	/// Completes when the bot is on the server: in the last channel of the settings if it still can be joined, else in
	/// their channel if it can be joined, else in the default channel. When it throws, nothing is left of the connection.
	/// </summary>
	/// <returns>Why the bot is not in the channel of the settings; <c>null</c> when it is, or when it is in the last one.</returns>
	/// <exception cref="VoiceConnectionException">The connection could not be established.</exception>
	Task<string?> ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken);

	/// <summary>
	/// Leaves the server, if connected. Once it has completed, nothing is left of the connection;
	/// cancelling only means not to wait for the server any longer.
	/// </summary>
	Task DisconnectAsync(CancellationToken cancellationToken);
}

/// <param name="Channel">Path or ID of the channel to join; <c>null</c> for the default channel of the server.</param>
/// <param name="LastChannel">
/// The channel someone moved the bot to before it lost the connection, as the voice connection reported it.
/// Joined instead of <paramref name="Channel"/> while it exists, so that the bot does not leave it on its own.
/// </param>
public sealed record ConnectionSettings(
	string ServerAddress,
	string Nickname,
	string? Channel,
	Secret Identity,
	Secret? ServerPassword,
	Secret? ChannelPassword,
	string? LastChannel = null);

public abstract record ConnectionEvent
{
	private ConnectionEvent() { }

	/// <summary>The connection is gone.</summary>
	public sealed record Lost(ConnectionFailure Failure, string Reason) : ConnectionEvent;

	/// <summary>Someone moved the bot to another channel, or kicked it out of its channel.</summary>
	/// <param name="Channel">The channel the bot is in now, in a form the settings of a connection take.</param>
	public sealed record Moved(string Channel) : ConnectionEvent;
}

/// <summary>Why a connection could not be established or ended.</summary>
public enum ConnectionFailure
{
	/// <summary>Trying again later may help: the server cannot be reached, restarts, is full, and so on.</summary>
	Transient,
	WrongServerPassword,
	Banned,
	SecurityLevelTooLow,
	KickedFromServer,

	/// <summary>The identity of the bot is missing or cannot be used.</summary>
	InvalidIdentity,
}

/// <summary>A connection could not be established. The message says why and contains no secrets.</summary>
public sealed class VoiceConnectionException(string message, ConnectionFailure failure = ConnectionFailure.Transient)
	: Exception(message)
{
	public ConnectionFailure Failure { get; } = failure;
}
