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
	/// Completes when the bot is on the server, in the channel of the settings if it can be joined.
	/// When it throws, nothing is left of the connection.
	/// </summary>
	/// <exception cref="VoiceConnectionException">The connection could not be established.</exception>
	Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken);

	/// <summary>
	/// Leaves the server, if connected. Once it has completed, nothing is left of the connection;
	/// cancelling only means not to wait for the server any longer.
	/// </summary>
	Task DisconnectAsync(CancellationToken cancellationToken);
}

public sealed record ConnectionSettings(
	string ServerAddress,
	string Nickname,
	string? Channel,
	Secret Identity,
	Secret? ServerPassword,
	Secret? ChannelPassword);

public abstract record ConnectionEvent
{
	private ConnectionEvent() { }

	/// <summary>The connection is gone.</summary>
	public sealed record Lost(string Reason) : ConnectionEvent;
}

/// <summary>A connection could not be established. The message says why and contains no secrets.</summary>
public sealed class VoiceConnectionException(string message) : Exception(message);
