using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace Fossegrim.Release;

/// <summary>
/// A download: files in a folder of the package's name. Packages for Windows are .zip files, the others .tar.gz,
/// which keeps which files are programs.
/// </summary>
internal sealed class Package(string name, bool zip)
{
	private const UnixFileMode Program = (UnixFileMode)0b111_101_101;
	private const UnixFileMode Document = (UnixFileMode)0b110_100_100;

	// The Unix file type in the attributes of a .zip entry.
	private const UnixFileMode RegularFile = (UnixFileMode)0x8000;

	/// <summary>The files that can be started.</summary>
	private static readonly string[] Programs = ["fossegrim", "fossegrim-server"];

	// By path in the package; a later file replaces an earlier one of the same path.
	private readonly SortedDictionary<string, Func<Stream>> files = new(StringComparer.Ordinal);

	public void Add(string path, string source) => files[path] = () => File.OpenRead(source);

	public void AddText(string path, string text) => files[path] = () => new MemoryStream(Encoding.UTF8.GetBytes(text));

	/// <summary>Adds the files of a published program, without debug symbols: the release builds embed its own.</summary>
	public void AddPublished(string source, string path)
	{
		foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
			.Where(file => !file.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)))
			Add(Combine(path, Path.GetRelativePath(source, file).Replace('\\', '/')), file);
	}

	/// <returns>The path of the package.</returns>
	public string Write(string directory)
	{
		var package = Path.Combine(directory, name + (zip ? ".zip" : ".tar.gz"));
		if (zip)
			WriteZip(package);
		else
			WriteTar(package);
		return package;
	}

	private void WriteZip(string package)
	{
		using var archive = ZipFile.Open(package, ZipArchiveMode.Create);
		foreach (var (path, open) in files)
		{
			var entry = archive.CreateEntry($"{name}/{path}", CompressionLevel.SmallestSize);
			entry.ExternalAttributes = (int)(RegularFile | ModeOf(path)) << 16;
			using var source = open();
			using var target = entry.Open();
			source.CopyTo(target);
		}
	}

	private void WriteTar(string package)
	{
		using var file = File.Create(package);
		using var gzip = new GZipStream(file, CompressionLevel.SmallestSize);
		using var writer = new TarWriter(gzip, TarEntryFormat.Pax);
		foreach (var (path, open) in files)
		{
			using var source = open();
			writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, $"{name}/{path}") { Mode = ModeOf(path), DataStream = source });
		}
	}

	private static UnixFileMode ModeOf(string path) => Programs.Contains(Path.GetFileName(path)) ? Program : Document;

	private static string Combine(string directory, string path) => directory.Length == 0 ? path : $"{directory}/{path}";
}
