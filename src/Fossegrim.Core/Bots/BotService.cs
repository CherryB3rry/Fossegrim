namespace Fossegrim.Core.Bots;

/// <summary>Use cases around bots. Checks here who may do what.</summary>
public sealed class BotService(BotManager manager, IVoiceIdentities identities)
{
	public Result<IReadOnlyList<BotState>> List(Requester by) =>
		by.IsAtLeast(RequesterRole.Operator) ? manager.All.Select(bot => bot.State).ToList() : Refusal.Forbidden;

	/// <summary>Anyone may know it, since it says nothing about any of the bots.</summary>
	public BotCount Count()
	{
		var states = manager.All.Select(bot => bot.State.Connection.State).ToList();
		return new BotCount(states.Count, states.Count(state => state == ConnectionState.Connected));
	}

	/// <summary>Creates a bot with a new identity. It is not connected yet.</summary>
	public Result<BotState> Create(BotSettings settings, PasswordChanges passwords, Requester by)
	{
		if (!by.IsAtLeast(RequesterRole.Owner))
			return Refusal.Forbidden;
		return Validate(settings, passwords).Then<BotState>(valid =>
		{
			var secrets = new BotSecrets(identities.Create(), null, null).With(passwords);
			return manager.Create(new BotConfiguration(valid, secrets, ChatRoles.Default)).State;
		});
	}

	/// <summary>
	/// Takes the bot off its server and stops it, then forgets it with its identity and passwords. Waits until it has left.
	/// </summary>
	/// <returns>The state of the bot when it was deleted.</returns>
	public Task<Result<BotState>> Delete(Guid id, Requester by) =>
		Find(id, by, RequesterRole.Owner).Then<BotState>(async bot =>
			await manager.Delete(bot) ? bot.State : Refusal.BotNotFound);

	public Result<BotState> State(Guid id, Requester by) =>
		Find(id, by, RequesterRole.Operator).Then<BotState>(bot => bot.State);

	/// <summary>Whether the requester may follow the changes of the bot: whoever may see its state.</summary>
	public Result<BotState> Watch(Guid id, Requester by) => State(id, by);

	public Task<Result<BotState>> Connect(Guid id, Requester by) =>
		Find(id, by, RequesterRole.Operator).Then(bot => bot.Connect());

	public Task<Result<BotState>> Disconnect(Guid id, Requester by) =>
		Find(id, by, RequesterRole.Operator).Then(bot => bot.Disconnect());

	/// <summary>
	/// Adds a link or search term to the queue at once, and resolves it beside. The item is played once it is resolved and
	/// nothing else plays. A playlist puts its tracks in place of the item, up to the playlist limit.
	/// </summary>
	/// <param name="origin">Where to answer in chat; <c>null</c> for a request that did not come by chat.</param>
	/// <returns>The ID of the new item.</returns>
	public Task<Result<Guid>> Enqueue(Guid id, string query, Requester by, ChatOrigin? origin = null) =>
		Enqueuing(id, by).Then(bot => bot.Enqueue(query, by, origin));

	/// <summary>Why the requester may not add anything to the queue; <c>null</c> when it may.</summary>
	public Refusal? MayEnqueue(Guid id, Requester by) => Enqueuing(id, by) is Result<Bot>.Refused(var reason) ? reason : null;

	/// <summary>The last played tracks, newest first.</summary>
	public Result<IReadOnlyList<HistoryEntry>> History(Guid id, Requester by) =>
		Find(id, by, RequesterRole.Operator).Then<IReadOnlyList<HistoryEntry>>(bot =>
			new Result<IReadOnlyList<HistoryEntry>>.Ok(bot.History));

	/// <summary>What plays and what follows. Anyone who may listen may know it.</summary>
	public Result<PlaybackView> Playback(Guid id, Requester by) =>
		Find(id, by, RequesterRole.Listener, control: false).Then<PlaybackView>(bot => new PlaybackView(bot.State.Player, bot.State.Queue));

	/// <summary>Resumes what is paused, or starts the queue when nothing plays.</summary>
	public Task<Result<PlayerView>> Play(Guid id, Requester by) =>
		Find(id, by, RequesterRole.DJ).Then(bot => bot.Play());

	/// <summary>Holds the current item where it is.</summary>
	public Task<Result<PlayerView>> Pause(Guid id, Requester by) =>
		Find(id, by, RequesterRole.DJ).Then(bot => bot.Pause());

	/// <summary>Drops the current item and keeps the queue. Nothing plays until someone plays or adds something.</summary>
	public Task<Result<PlayerView>> Stop(Guid id, Requester by) =>
		Find(id, by, RequesterRole.DJ).Then(bot => bot.StopPlayer());

	/// <summary>
	/// Takes an item out of the queue. When it is the current item, the next one plays. Listeners may only remove what
	/// they asked for.
	/// </summary>
	/// <returns>The item as it was removed.</returns>
	public Task<Result<QueueItem>> Remove(Guid id, Guid item, Requester by) =>
		Find(id, by, RequesterRole.Listener).Then(bot => bot.Remove(item, OwnItemsOnly(by)));

	/// <summary>
	/// Like <see cref="Remove"/>, for the item at a place in the queue as it is when the request arrives: from 1 for the item
	/// that plays next. Any other number is not found.
	/// </summary>
	public Task<Result<QueueItem>> RemoveAt(Guid id, int number, Requester by) =>
		Find(id, by, RequesterRole.Listener).Then(bot =>
			bot.State.Queue is var queue && number >= 1 && number <= queue.Count
				? bot.Remove(queue[number - 1].Id, OwnItemsOnly(by))
				: Task.FromResult<Result<QueueItem>>(Refusal.ItemNotFound));

	/// <summary>Puts an item of the queue at another place.</summary>
	/// <param name="position">From 0 for the item that plays next; beyond the end for the last place.</param>
	/// <returns>The item that was moved.</returns>
	public Task<Result<QueueItem>> Move(Guid id, Guid item, int position, Requester by) =>
		Find(id, by, RequesterRole.DJ).Then(bot => bot.Move(item, position));

	/// <summary>
	/// Goes on at another position of the current item, from 0 to its end. What is paused stays paused there.
	/// </summary>
	/// <param name="current">The item the requester saw playing; when another one plays by now, nothing changes.</param>
	public Task<Result<PlayerView>> Seek(Guid id, Guid current, TimeSpan position, Requester by) =>
		Find(id, by, RequesterRole.DJ).Then(bot => bot.Seek(current, position));

	/// <param name="volume">From 0 to <see cref="PlayerView.MaxVolume"/>.</param>
	public Task<Result<PlayerView>> SetVolume(Guid id, int volume, Requester by) =>
		Find(id, by, RequesterRole.DJ).Then(bot => bot.SetVolume(volume));

	/// <summary>Plays the next item, also when paused. Listeners may only skip what they asked for.</summary>
	/// <param name="current">The item the requester saw playing; when another one plays by now, nothing is skipped.</param>
	public Task<Result<PlayerView>> Skip(Guid id, Guid current, Requester by) =>
		Find(id, by, RequesterRole.Listener).Then(bot => bot.Skip(current, OwnItemsOnly(by)));

	/// <summary>
	/// Like <see cref="Skip"/>, for what plays when the request arrives, so that two such requests at once skip one track.
	/// </summary>
	/// <returns>The item that was skipped.</returns>
	public Task<Result<QueueItem>> SkipCurrent(Guid id, Requester by) =>
		Find(id, by, RequesterRole.Listener).Then(async bot =>
			bot.State.Player.Current is { } current
				? (await bot.Skip(current.Id, OwnItemsOnly(by))).Then<QueueItem>(_ => current)
				: Refusal.NothingPlaying);

	/// <summary>
	/// Lets the bot write in chat, after what it is writing already. For answers to chat commands; nothing happens for a bot
	/// that does not exist.
	/// </summary>
	public void Answer(Guid id, ChatTarget target, ChatNotice notice) => manager.Find(id)?.Answer(target, notice);

	/// <summary>Who wrote a chat message to the bot, with what the chat roles of the bot allow the sender.</summary>
	public Result<Requester> ChatRequester(Guid id, ChatSender sender) =>
		manager.Find(id) is { } bot ? bot.Configuration.Roles.RequesterOf(sender) : Refusal.BotNotFound;

	/// <summary>Every chat message to any of the bots, with the ID of the bot. Raised on any thread.</summary>
	public event Action<Guid, ChatMessage>? ChatMessageReceived
	{
		add => manager.ChatMessageReceived += value;
		remove => manager.ChatMessageReceived -= value;
	}

	public Result<BotConfigurationView> Configuration(Guid id, Requester by) =>
		Find(id, by, RequesterRole.Owner).Then<BotConfigurationView>(bot => bot.Configuration.View);

	/// <summary>
	/// Takes effect with the next connection, and whether the bot connects when the server starts with the next start.
	/// Another server address drops the passwords that are not given again.
	/// </summary>
	/// <param name="keepConnectOnStart">
	/// Whether <see cref="BotSettings.ConnectOnStart"/> stays as it is, for a requester that does not know it.
	/// </param>
	public Task<Result<BotConfigurationView>> Configure(Guid id, BotSettings settings, PasswordChanges passwords, Requester by,
		bool keepConnectOnStart = false) =>
		Find(id, by, RequesterRole.Owner).Then(bot =>
			Validate(settings, passwords).Then(valid =>
				bot.Configure(current => current.With(
					keepConnectOnStart ? valid with { ConnectOnStart = current.Settings.ConnectOnStart } : valid, passwords))));

	/// <summary>Who may control the bot in chat.</summary>
	public Result<ChatRoles> Roles(Guid id, Requester by) =>
		Find(id, by, RequesterRole.Owner).Then<ChatRoles>(bot => bot.Configuration.Roles);

	/// <summary>Replaces who may control the bot in chat. Takes effect with the next chat message.</summary>
	public Task<Result<ChatRoles>> SetRoles(Guid id, ChatRoles roles, Requester by) =>
		Find(id, by, RequesterRole.Owner).Then(bot =>
			roles.Validated().Then(async valid =>
				(await bot.Configure(current => current with { Roles = valid })).Then<ChatRoles>(changed => changed.Roles)));

	/// <summary>The server groups of the voice server, to choose DJ groups from. Only known while the bot is connected.</summary>
	public Task<Result<IReadOnlyList<ServerGroup>>> ServerGroups(Guid id, Requester by) =>
		Find(id, by, RequesterRole.Owner).Then(bot => bot.ServerGroups());

	/// <summary>The users on the voice server, to make DJs. Only known while the bot is connected.</summary>
	public Task<Result<IReadOnlyList<VoiceUser>>> OnlineUsers(Guid id, Requester by) =>
		Find(id, by, RequesterRole.Owner).Then(bot => bot.OnlineUsers());

	/// <summary>Replaces the identity of the bot. Takes effect with the next connection.</summary>
	/// <param name="keyOffset">The key offset of identities that are kept without it.</param>
	public Task<Result<BotConfigurationView>> ImportIdentity(Guid id, Secret identity, ulong keyOffset, Requester by) =>
		Find(id, by, RequesterRole.Owner).Then(bot =>
			identities.Import(identity, keyOffset) is { } imported
				? bot.Configure(current => current with { Secrets = current.Secrets with { Identity = imported } })
				: Task.FromResult<Result<BotConfigurationView>>(Refusal.InvalidIdentity));

	/// <param name="control">
	/// Whether the requester wants more than to know what plays, which a <see cref="Requester.Restriction"/> forbids.
	/// </param>
	private Result<Bot> Find(Guid id, Requester by, RequesterRole minimum, bool control = true)
	{
		if (control && by.Restriction is { } restriction)
			return restriction;
		if (!by.IsAtLeast(minimum))
			return Refusal.Forbidden;
		return manager.Find(id) is { } bot ? bot : Refusal.BotNotFound;
	}

	/// <summary>A Listener may add to the queue only when the chat roles of the bot allow it.</summary>
	private Result<Bot> Enqueuing(Guid id, Requester by) =>
		Find(id, by, RequesterRole.Listener).Then<Bot>(bot =>
			by.IsAtLeast(RequesterRole.DJ) || bot.Configuration.Roles.ListenersMayPlay ? bot : Refusal.Forbidden);

	/// <summary>The requester whose items alone a Listener may skip or remove; <c>null</c> for anyone's.</summary>
	private static string? OwnItemsOnly(Requester by) => by.IsAtLeast(RequesterRole.DJ) ? null : by.Id;

	private static Result<BotSettings> Validate(BotSettings settings, PasswordChanges passwords) =>
		passwords.AreValid ? settings.Validated() : Refusal.InvalidPassword;
}
