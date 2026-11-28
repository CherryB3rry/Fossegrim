namespace Fossegrim.Release.Tests;

/// <summary>Writes what dotnet publish of the app writes for a platform, with made-up contents.</summary>
internal sealed class FakePublisher : IPublisher
{
	public List<string> Published { get; } = [];

	public void PublishApp(string runtime, string directory)
	{
		Published.Add(runtime);
		var exe = runtime.StartsWith("win-", StringComparison.Ordinal) ? ".exe" : "";
		Write(directory, "fossegrim" + exe, $"app for {runtime}");
		Write(directory, "server/fossegrim-server" + exe, $"server for {runtime}");
		Write(directory, "server/INSTALL.md", "the guide");
		Write(directory, "server/fossegrim.service", "the unit");
		// Symbols of native libraries come with some packages, such as SkiaSharp's for Windows.
		Write(directory, "libSkiaSharp.pdb", "symbols");
		Write(directory, "server/fossegrim-server.pdb", "symbols");
	}

	public static void Write(string directory, string path, string content)
	{
		var file = Path.Combine(directory, path);
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		File.WriteAllText(file, content);
	}
}
