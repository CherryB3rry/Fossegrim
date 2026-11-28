using System.Diagnostics;

namespace Fossegrim.Release;

/// <summary>Publishes the app with dotnet publish; the app project publishes the server into its folder server.</summary>
internal sealed class DotnetPublisher(string repository) : IPublisher
{
	public void PublishApp(string runtime, string directory)
	{
		var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
		{
			ArgumentList =
			{
				"publish", Path.Combine(repository, "src", "Fossegrim.App", "Fossegrim.App.csproj"),
				"--configuration", "Release",
				"--runtime", runtime,
				"--output", directory,
				// Stack traces in the logs keep their line numbers, without .pdb files next to the programs.
				"-p:DebugType=embedded",
				"--nologo",
			},
			UseShellExecute = false,
		};
		using var process = Process.Start(start) ?? throw new InvalidOperationException("dotnet could not be started.");
		process.WaitForExit();
		if (process.ExitCode != 0)
			throw new InvalidOperationException($"dotnet publish for {runtime} failed with exit code {process.ExitCode}.");
	}
}
