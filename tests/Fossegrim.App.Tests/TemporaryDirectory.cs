namespace Fossegrim.App.Tests;

internal sealed class TemporaryDirectory : IDisposable
{
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("fossegrim-app-test-");

	/// <summary>A path inside the temporary directory that does not exist yet.</summary>
	public string NewPath(string name) => Path.Combine(directory.FullName, name);

	public void Dispose() => directory.Delete(recursive: true);
}
