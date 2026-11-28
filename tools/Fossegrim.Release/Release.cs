using System.Security.Cryptography;

namespace Fossegrim.Release;

internal sealed record ReleaseOptions(string Repository, string Output, string Work, IReadOnlyList<string> Runtimes);

/// <summary>Publishes the app, with the server in it, for one platform.</summary>
internal interface IPublisher
{
	void PublishApp(string runtime, string directory);
}

/// <summary>Builds the downloads of a release: the server and the app for each platform.</summary>
internal static class Release
{
	/// <summary>The documents in the root of the repository that every package carries.</summary>
	private static readonly string[] Documents = ["INSTALL.md", "LICENSE", "LICENSE_COMPLETE", "NOTICE"];

	/// <summary>The checksums of the packages, in the format of sha256sum.</summary>
	public const string ChecksumFile = "SHA256SUMS.txt";

	/// <returns>The paths of the packages and of the checksum file.</returns>
	public static IReadOnlyList<string> Build(ReleaseOptions options, IPublisher publisher)
	{
		var version = File.ReadAllText(Path.Combine(options.Repository, "version.txt")).Trim();
		Directory.CreateDirectory(options.Output);
		var packages = new List<string>();
		foreach (var runtime in options.Runtimes)
		{
			var published = Path.Combine(options.Work, runtime);
			// A publish leaves files of an earlier build where they are.
			if (Directory.Exists(published))
				Directory.Delete(published, recursive: true);
			publisher.PublishApp(runtime, published);

			var windows = runtime.StartsWith("win-", StringComparison.Ordinal);
			var server = new Package($"fossegrim-server-{version}-{runtime}", zip: windows);
			server.AddPublished(Path.Combine(published, "server"), "");
			AddDocuments(server, options.Repository);
			packages.Add(server.Write(options.Output));

			var app = new Package($"fossegrim-{version}-{runtime}", zip: windows);
			if (runtime.StartsWith("osx-", StringComparison.Ordinal))
			{
				app.AddPublished(published, "Fossegrim.app/Contents/MacOS");
				app.AddText("Fossegrim.app/Contents/Info.plist", AppBundle.InfoPlist(version));
			}
			else
				app.AddPublished(published, "");
			AddDocuments(app, options.Repository);
			packages.Add(app.Write(options.Output));
		}

		var checksums = Path.Combine(options.Output, ChecksumFile);
		File.WriteAllLines(checksums, packages
			.Select(Path.GetFileName)
			.Order(StringComparer.Ordinal)
			.Select(name => $"{Checksum(Path.Combine(options.Output, name!))}  {name}"));
		return [.. packages, checksums];
	}

	private static string Checksum(string file)
	{
		using var stream = File.OpenRead(file);
		return Convert.ToHexStringLower(SHA256.HashData(stream));
	}

	private static void AddDocuments(Package package, string repository)
	{
		foreach (var document in Documents)
			package.Add(document, Path.Combine(repository, document));
	}
}
