using System.Formats.Tar;
using System.IO.Compression;

namespace Fossegrim.Release.Tests;

/// <summary>What a package of the release holds: its files by path, with contents and Unix modes.</summary>
internal static class Packages
{
	public sealed record Entry(string Content, UnixFileMode Mode);

	public static Dictionary<string, Entry> Read(string package) =>
		package.EndsWith(".zip", StringComparison.Ordinal) ? ReadZip(package) : ReadTar(package);

	private static Dictionary<string, Entry> ReadTar(string package)
	{
		var entries = new Dictionary<string, Entry>();
		using var file = File.OpenRead(package);
		using var gzip = new GZipStream(file, CompressionMode.Decompress);
		using var reader = new TarReader(gzip);
		while (reader.GetNextEntry() is { } entry)
		{
			if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
				continue;
			using var content = new StreamReader(entry.DataStream!);
			entries.Add(entry.Name, new Entry(content.ReadToEnd(), entry.Mode));
		}
		return entries;
	}

	private static Dictionary<string, Entry> ReadZip(string package)
	{
		using var zip = ZipFile.OpenRead(package);
		return zip.Entries.Where(entry => !entry.FullName.EndsWith('/')).ToDictionary(
			entry => entry.FullName,
			entry =>
			{
				using var content = new StreamReader(entry.Open());
				return new Entry(content.ReadToEnd(), (UnixFileMode)((entry.ExternalAttributes >> 16) & 0x1FF));
			});
	}
}
