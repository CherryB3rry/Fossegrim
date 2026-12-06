using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Fossegrim.Media.Tools;

/// <summary>
/// The official releases of yt-dlp on GitHub. Only files of yt-dlp's own releases are fetched, whatever the answers of
/// GitHub name. Sends nothing about the server or its users.
/// </summary>
public sealed partial class GitHubReleases : IDisposable
{
	private const string LatestRelease = "https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest";
	private const string Downloads = "https://github.com/yt-dlp/yt-dlp/releases/download/";
	private const string ChecksumFile = "SHA2-256SUMS";

	private static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(10);
	private const int MaxAnswerBytes = 1024 * 1024;
	private const long MaxProgramBytes = 256 * 1024 * 1024;

	private readonly HttpClient http;
	private readonly TimeProvider time;

	/// <param name="handler">Sends the requests; tests give one that answers with recorded releases.</param>
	public GitHubReleases(HttpMessageHandler handler, TimeProvider time)
	{
		this.time = time;
		http = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
		// GitHub refuses requests without one.
		http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Fossegrim", null));
	}

	/// <exception cref="ToolDownloadException">GitHub cannot be reached or gave an answer that cannot be used.</exception>
	internal async Task<YtDlpRelease> LatestAsync(CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, LatestRelease);
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
		var answer = await ReadAsync(request, cancellationToken);
		JsonRelease release;
		try
		{
			release = JsonSerializer.Deserialize<JsonRelease>(answer) ?? throw new JsonException();
		}
		catch (JsonException)
		{
			throw new ToolDownloadException("GitHub's answer about the latest release cannot be read.");
		}
		if (release.TagName is not { } version || !VersionPattern().IsMatch(version))
			throw new ToolDownloadException("The latest release has no version.");
		var assets = new Dictionary<string, Uri>(StringComparer.Ordinal);
		foreach (var asset in release.Assets ?? [])
			if (asset.Name is { } name && asset.Address is { } address
				&& Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.AbsoluteUri == $"{Downloads}{version}/{name}")
				assets[name] = uri;
		return new YtDlpRelease(version, assets);
	}

	/// <summary>The SHA-256 checksum that the release lists for one of its files, in lower case.</summary>
	/// <exception cref="ToolDownloadException">There is no checksum for it, or it cannot be fetched.</exception>
	internal async Task<string> ChecksumAsync(YtDlpRelease release, string asset, CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, release.AddressOf(ChecksumFile));
		var checksums = await ReadAsync(request, cancellationToken);
		// GNU coreutils: "<64 hex digits>  <name>", or with "*" before the name for binary mode.
		foreach (var line in checksums.Split('\n', StringSplitOptions.TrimEntries))
			if (ChecksumLine().Match(line) is { Success: true } match && match.Groups["name"].Value == asset)
				return match.Groups["hash"].Value.ToLowerInvariant();
		throw new ToolDownloadException($"The release {release.Version} lists no checksum for {asset}.");
	}

	/// <summary>Writes a file of the release to <paramref name="path"/>, executable on Unix.</summary>
	/// <returns>The SHA-256 checksum of what was written, in lower case.</returns>
	/// <exception cref="ToolDownloadException">The file cannot be fetched; nothing then remains at <paramref name="path"/>.</exception>
	internal async Task<string> DownloadAsync(YtDlpRelease release, string asset, string path, CancellationToken cancellationToken)
	{
		using var timeout = new CancellationTokenSource(DownloadTimeout, time);
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
		using var request = new HttpRequestMessage(HttpMethod.Get, release.AddressOf(asset));
		try
		{
			using var response = await SendAsync(request, cancellation.Token);
			await using var body = await response.Content.ReadAsStreamAsync(cancellation.Token);
			using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
			var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
			// Windows refuses this setting even when it is null.
			if (!OperatingSystem.IsWindows())
				options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
			await using (var file = new FileStream(path, options))
			{
				var buffer = new byte[64 * 1024];
				long total = 0;
				int read;
				while ((read = await body.ReadAsync(buffer, cancellation.Token)) > 0)
				{
					total += read;
					if (total > MaxProgramBytes)
						throw new ToolDownloadException($"{asset} is larger than {MaxProgramBytes / 1024 / 1024} MB.");
					hash.AppendData(buffer, 0, read);
					await file.WriteAsync(buffer.AsMemory(0, read), cancellation.Token);
				}
			}
			return Convert.ToHexStringLower(hash.GetHashAndReset());
		}
		catch (Exception e)
		{
			File.Delete(path);
			if (e is OperationCanceledException && timeout.IsCancellationRequested)
				throw new ToolDownloadException($"{asset} could not be downloaded within {DownloadTimeout.TotalMinutes:0} minutes.");
			if (e is HttpRequestException or IOException)
				throw new ToolDownloadException($"{asset} could not be downloaded: {e.Message}");
			throw;
		}
	}

	public void Dispose() => http.Dispose();

	private async Task<string> ReadAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		using var timeout = new CancellationTokenSource(AnswerTimeout, time);
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
		try
		{
			using var response = await SendAsync(request, cancellation.Token);
			if (response.Content.Headers.ContentLength > MaxAnswerBytes)
				throw new ToolDownloadException($"GitHub's answer from {request.RequestUri} is too large.");
			await using var body = await response.Content.ReadAsStreamAsync(cancellation.Token);
			var kept = new MemoryStream();
			var buffer = new byte[16 * 1024];
			int read;
			while ((read = await body.ReadAsync(buffer, cancellation.Token)) > 0)
			{
				if (kept.Length + read > MaxAnswerBytes)
					throw new ToolDownloadException($"GitHub's answer from {request.RequestUri} is too large.");
				kept.Write(buffer, 0, read);
			}
			return Encoding.UTF8.GetString(kept.GetBuffer(), 0, (int)kept.Length);
		}
		catch (OperationCanceledException) when (timeout.IsCancellationRequested)
		{
			throw new ToolDownloadException($"GitHub did not answer within {AnswerTimeout.TotalSeconds:0} seconds.");
		}
		catch (Exception e) when (e is HttpRequestException or IOException)
		{
			throw new ToolDownloadException($"GitHub cannot be reached: {e.Message}");
		}
	}

	private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
		if (response.IsSuccessStatusCode)
			return response;
		response.Dispose();
		throw new ToolDownloadException($"GitHub answered {(int)response.StatusCode} for {request.RequestUri}.");
	}

	// Stable releases are dates, nightly ones have the time after it.
	[GeneratedRegex(@"^\d{4}\.\d{2}\.\d{2}(\.\d{1,6})?$")]
	private static partial Regex VersionPattern();

	[GeneratedRegex(@"^(?<hash>[0-9a-fA-F]{64}) [ *](?<name>\S+)$")]
	private static partial Regex ChecksumLine();

	private sealed class JsonRelease
	{
		[JsonPropertyName("tag_name")]
		public string? TagName { get; set; }

		[JsonPropertyName("assets")]
		public List<JsonAsset>? Assets { get; set; }
	}

	private sealed class JsonAsset
	{
		[JsonPropertyName("name")]
		public string? Name { get; set; }

		[JsonPropertyName("browser_download_url")]
		public string? Address { get; set; }
	}
}

/// <param name="Version">The tag of the release, which is also what <c>yt-dlp --version</c> prints.</param>
/// <param name="Assets">The files of the release by name, each at its place in yt-dlp's releases.</param>
internal sealed record YtDlpRelease(string Version, IReadOnlyDictionary<string, Uri> Assets)
{
	public Uri AddressOf(string asset) => Assets.TryGetValue(asset, out var address)
		? address
		: throw new ToolDownloadException($"The release {Version} has no file {asset}.");
}

/// <summary>A release of a tool could not be fetched or was not what it should be.</summary>
internal sealed class ToolDownloadException(string message) : Exception(message);
