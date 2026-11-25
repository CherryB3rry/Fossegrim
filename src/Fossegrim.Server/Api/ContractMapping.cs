using ContractRole = Fossegrim.Contracts.DeviceRole;
using CoreRole = Fossegrim.Core.Devices.DeviceRole;

namespace Fossegrim.Server.Api;

internal static class ContractMapping
{
	public static ContractRole ToContract(this CoreRole role) => role switch
	{
		CoreRole.Owner => ContractRole.Owner,
		CoreRole.Operator => ContractRole.Operator,
		_ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
	};
}
