namespace Fossegrim.Server;

/// <summary>A command of the program cannot be carried out. The message is shown to the user and says what to do.</summary>
internal sealed class CommandException(string message) : Exception(message);
