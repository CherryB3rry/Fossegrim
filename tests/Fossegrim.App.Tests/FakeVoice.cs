using System.Collections.Immutable;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Media;

namespace Fossegrim.App.Tests;

/// <summary>Stands for all voice servers: every bot connects at once, until the test takes the connection away.</summary>
internal sealed class FakeVoice : IVoiceConnectionFactory
{
	private ImmutableList<FakeVoiceConnection> connections = [];

	/// <summary>The connection of the only bot.</summary>
	public FakeVoiceConnection Connection => Assert.Single(connections);

	public IVoiceConnection Create()
	{
		var connection = new FakeVoiceConnection();
		ImmutableInterlocked.Update(ref connections, all => all.Add(connection));
		return connection;
	}
}

internal sealed class FakeVoiceConnection : IVoiceConnection
{
	public event Action<ConnectionEvent>? ConnectionChanged;

	public event Action<ChatMessage>? MessageReceived
	{
		add { }
		remove { }
	}

	public IAudioPlayback Audio { get; } = new SilentPlayback();

	/// <summary>The bot loses its connection in a way that trying again cannot fix, so that it waits for someone.</summary>
	public void Kick(string reason) => ConnectionChanged?.Invoke(new ConnectionEvent.Lost(ConnectionFailure.KickedFromServer, reason));

	/// <summary>What the bot connected with last; <c>null</c> before it connected.</summary>
	public ConnectionSettings? Settings { get; private set; }

	public Task<string?> ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken)
	{
		Settings = settings;
		return Task.FromResult<string?>(null);
	}

	public Task DisconnectAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task SendChatAsync(ChatTarget target, string text, CancellationToken cancellationToken) => Task.CompletedTask;

	public Task SetDescriptionAsync(string text, CancellationToken cancellationToken) => Task.CompletedTask;

	public Task<IReadOnlyList<ServerGroup>> ServerGroupsAsync(CancellationToken cancellationToken) =>
		Task.FromResult<IReadOnlyList<ServerGroup>>([]);

	public Task<IReadOnlyList<VoiceUser>> OnlineUsersAsync(CancellationToken cancellationToken) =>
		Task.FromResult<IReadOnlyList<VoiceUser>>([]);

	private sealed class SilentPlayback : IAudioPlayback
	{
		public event Action<PlaybackEvent>? Changed
		{
			add { }
			remove { }
		}

		public void Play(IAudioSource source) => source.Dispose();

		public void Stop() { }

		public int Volume { set { } }

		public bool Paused { set { } }
	}
}
