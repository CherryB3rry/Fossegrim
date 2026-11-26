using Microsoft.Extensions.Logging;
using TSLib.Commands;
using TSLib.Full;
using TSLib.Helper;
using TSLib.Scheduler;
using TSLib.Testing;

namespace TSLib.Tests.Logging;

using LogLevel = Microsoft.Extensions.Logging.LogLevel;

/// <summary>Runs everything that handles secrets against a server, with every log on, and searches all that was logged.</summary>
[Collection(nameof(TsLogging))]
public sealed class NoSecretsInLogsTests : IAsyncLifetime
{
	private const string ServerPassword = "server pw/Sekret1";
	private const string ChannelPassword = "channel pw|Sekret2";
	private const string PrivilegeKey = "privilegeKey+Sekret3";
	private const string TransferKey = "transferKeySekret4";
	private const string ChatToServer = "chat to the server Sekret5";
	private const string ChatFromServer = "chat from the server Sekret6";
	private const string QuitMessage = "quit message Sekret7";

	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	private static readonly IdentityData Identity = IdentityData.GenerateNewIdentity(8);

	private readonly RecordingLoggerProvider recorder = new();
	private readonly ILoggerFactory factory;
	private readonly FakeTeamSpeakServer server = FakeTeamSpeakServer.Start();
	private readonly DedicatedTaskScheduler scheduler = new(new Id(3));
	private readonly TsFullClient client;

	public NoSecretsInLogsTests()
	{
		factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(recorder));
		TsLogging.LoggerFactory = factory;
		client = new TsFullClient(scheduler) { QuitMessage = QuitMessage };
		server.TransferKey = TransferKey;
		server.File = "the file"u8.ToArray();
	}

	private static string[] Secrets =>
	[
		ServerPassword,
		TsCrypt.HashPassword(ServerPassword),
		ChannelPassword,
		TsCrypt.HashPassword(ChannelPassword),
		PrivilegeKey,
		TransferKey,
		ChatToServer,
		ChatFromServer,
		QuitMessage,
		Identity.PrivateKeyString,
		Identity.PublicKeyString,
		Identity.PublicAndPrivateKeyString,
		Identity.ToTsIdentity(),
	];

	[Fact]
	public async Task NothingSecretIsLoggedAtAnyLevel()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var chatReceived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		client.OnEachTextMessage += (_, _) => chatReceived.TrySetResult();

		var connected = await scheduler.InvokeAsync(() => client.Connect(new ConnectionDataFull(
			server.Address,
			Identity,
			username: "Logged",
			serverPassword: ServerPassword,
			defaultChannel: "Lobby",
			defaultChannelPassword: ChannelPassword))).WaitAsync(Patience, cancellation);
		Assert.True(connected.Ok, connected.Ok ? null : connected.Error.ErrorFormat());

		Assert.True((await scheduler.InvokeAsync(() => client.SendChannelMessage(ChatToServer)).WaitAsync(Patience, cancellation)).Ok);
		Assert.True((await scheduler.InvokeAsync(() => client.PrivilegeKeyUse(PrivilegeKey)).WaitAsync(Patience, cancellation)).Ok);
		using var file = new MemoryStream();
		var download = await scheduler.InvokeAsync(() =>
			client.DownloadFile(file, new ChannelId(1), "/file.txt", ChannelPassword, closeStream: false)).WaitAsync(Patience, cancellation);
		Assert.True(download.Ok, download.Ok ? null : download.Error.ErrorFormat());
		Assert.Equal("the file"u8.ToArray(), file.ToArray());
		server.Send(TsCommand.BuildToString("notifytextmessage",
			new CommandParameter("targetmode", 2),
			new CommandParameter("msg", ChatFromServer),
			new CommandParameter("invokerid", 5),
			new CommandParameter("invokername", "Someone")));
		await chatReceived.Task.WaitAsync(Patience, cancellation);
		await scheduler.InvokeAsync(() => client.Disconnect()).WaitAsync(Patience, cancellation);

		// The secrets really went over the connection.
		Assert.Contains(TsString.Escape(TsCrypt.HashPassword(ServerPassword)), await server.Received("clientinit", cancellation));
		Assert.Contains(TsString.Escape(ChannelPassword), await server.Received("ftinitdownload", cancellation));
		Assert.Contains(TsString.Escape(PrivilegeKey), await server.Received("privilegekeyuse", cancellation));
		// Every level was on: commands are logged, at Debug, and packets, at Trace.
		Assert.Contains(recorder.Entries, entry => entry.Level == LogLevel.Debug && entry.Message.Contains("clientinit"));
		Assert.Contains(recorder.Entries, entry => entry.Level == LogLevel.Trace && entry.Category.StartsWith("TSLib.PacketHandler"));

		foreach (var entry in recorder.Entries)
		{
			var secret = SecretForms.FindIn(entry.Everything, Secrets);
			Assert.True(secret is null, $"'{secret}' is in: {entry.Message}");
		}
	}

	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	public async ValueTask DisposeAsync()
	{
		client.Dispose();
		scheduler.Dispose();
		await server.DisposeAsync();
		TsLogging.LoggerFactory = null;
		factory.Dispose();
	}
}
