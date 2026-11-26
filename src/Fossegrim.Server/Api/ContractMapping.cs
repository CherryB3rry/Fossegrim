using Contracts = Fossegrim.Contracts;
using Core = Fossegrim.Core;

namespace Fossegrim.Server.Api;

internal static class ContractMapping
{
	public static Contracts.DeviceRole ToContract(this Core.Devices.DeviceRole role) => role switch
	{
		Core.Devices.DeviceRole.Owner => Contracts.DeviceRole.Owner,
		Core.Devices.DeviceRole.Operator => Contracts.DeviceRole.Operator,
		_ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
	};

	public static Core.Devices.DeviceRole ToCore(this Contracts.DeviceRole role) => role switch
	{
		Contracts.DeviceRole.Owner => Core.Devices.DeviceRole.Owner,
		Contracts.DeviceRole.Operator => Core.Devices.DeviceRole.Operator,
		_ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
	};

	public static Contracts.DeviceList ToContract(this Core.Devices.DeviceList list) =>
		new(list.Version, list.Devices.Select(ToContract).ToList());

	public static Contracts.PairedDevice ToContract(this Core.Devices.Device device) =>
		new(device.Id, device.Name, device.Role.ToContract(), device.CreatedAt, device.LastSeen);

	public static Contracts.ServerLogLevel ToContract(this Core.Settings.ServerLogLevel level) => level switch
	{
		Core.Settings.ServerLogLevel.Trace => Contracts.ServerLogLevel.Trace,
		Core.Settings.ServerLogLevel.Debug => Contracts.ServerLogLevel.Debug,
		Core.Settings.ServerLogLevel.Information => Contracts.ServerLogLevel.Information,
		Core.Settings.ServerLogLevel.Warning => Contracts.ServerLogLevel.Warning,
		Core.Settings.ServerLogLevel.Error => Contracts.ServerLogLevel.Error,
		Core.Settings.ServerLogLevel.Critical => Contracts.ServerLogLevel.Critical,
		_ => throw new ArgumentOutOfRangeException(nameof(level), level, null),
	};

	public static Core.Settings.ServerLogLevel ToCore(this Contracts.ServerLogLevel level) => level switch
	{
		Contracts.ServerLogLevel.Trace => Core.Settings.ServerLogLevel.Trace,
		Contracts.ServerLogLevel.Debug => Core.Settings.ServerLogLevel.Debug,
		Contracts.ServerLogLevel.Information => Core.Settings.ServerLogLevel.Information,
		Contracts.ServerLogLevel.Warning => Core.Settings.ServerLogLevel.Warning,
		Contracts.ServerLogLevel.Error => Core.Settings.ServerLogLevel.Error,
		Contracts.ServerLogLevel.Critical => Core.Settings.ServerLogLevel.Critical,
		_ => throw new ArgumentOutOfRangeException(nameof(level), level, null),
	};

	public static Contracts.BotSummary ToSummary(this Core.Bots.BotState state) =>
		new(state.Id, state.Nickname, state.Connection.ToContract());

	public static Contracts.BotState ToContract(this Core.Bots.BotState state) =>
		new(state.Id, state.Version, state.Nickname, state.Connection.ToContract());

	public static Contracts.BotStateChanged ToEvent(this Core.Bots.BotState state) =>
		new(state.Id, state.Version, state.Nickname, state.Connection.ToContract());

	/// <summary>Says about secrets only whether they are set.</summary>
	public static Contracts.BotSettings ToContract(this Core.Bots.BotConfiguration configuration) => new(
		configuration.Settings.ServerAddress,
		configuration.Settings.Nickname,
		configuration.Settings.Channel,
		configuration.Secrets.ServerPassword.ToContract(),
		configuration.Secrets.ChannelPassword.ToContract(),
		configuration.Secrets.Identity.ToContract());

	private static Contracts.SecretState ToContract(this Core.Bots.Secret? secret) =>
		secret is null ? Contracts.SecretState.NotSet : Contracts.SecretState.Set;

	private static Contracts.BotConnection ToContract(this Core.Bots.BotConnection connection) =>
		new(connection.State.ToContract(), connection.Reason, connection.ChannelProblem);

	private static Contracts.ConnectionState ToContract(this Core.Bots.ConnectionState state) => state switch
	{
		Core.Bots.ConnectionState.Stopped => Contracts.ConnectionState.Stopped,
		Core.Bots.ConnectionState.Connecting => Contracts.ConnectionState.Connecting,
		Core.Bots.ConnectionState.Connected => Contracts.ConnectionState.Connected,
		Core.Bots.ConnectionState.Backoff => Contracts.ConnectionState.Backoff,
		Core.Bots.ConnectionState.Failed => Contracts.ConnectionState.Failed,
		_ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
	};
}
