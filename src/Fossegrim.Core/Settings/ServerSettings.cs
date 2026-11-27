namespace Fossegrim.Core.Settings;

/// <summary>Settings of the whole server that Owners change at runtime.</summary>
/// <param name="NetworkAccess">Whether other machines shall reach the server. Takes effect on its next start.</param>
/// <param name="LogLevel">Takes effect at once.</param>
/// <param name="Tools">Takes effect at once.</param>
public sealed record ServerSettings(bool NetworkAccess, ServerLogLevel LogLevel, ToolSettings Tools);
