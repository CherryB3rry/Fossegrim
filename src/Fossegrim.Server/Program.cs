using Fossegrim.Server;
using Fossegrim.Server.Configuration;

// Only in the program of its own: the tests run the server in their process.
if (CommandLine.TryParse(args, out var commandLine, out _) && commandLine is { Command: ServerCommand.Run, IsDesktop: true })
	OwnSession.Enter();

return await ServerProgram.RunAsync(args, Console.Out, Console.Error);
