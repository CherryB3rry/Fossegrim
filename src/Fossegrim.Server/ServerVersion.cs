using System.Reflection;

namespace Fossegrim.Server;

internal static class ServerVersion
{
	public static readonly string Text = typeof(ServerVersion).Assembly
		.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
}
