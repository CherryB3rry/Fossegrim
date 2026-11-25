using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fossegrim.Server.Tests;

/// <summary>The server as other machines reach it: real web server and TLS, on a loopback socket.</summary>
public sealed class NetworkAccessTests : ServerTest
{
	[Theory]
	[InlineData("0.0.0.0:5443", "0.0.0.0:5443")]
	[InlineData("0.0.0.0", "0.0.0.0:5443")]
	[InlineData("[::]:6000", "[::]:6000")]
	[InlineData("192.0.2.1:5443", "192.0.2.1:5443")]
	public async Task AddressOfTheNetworkIsServedWithHttpsOnly(string listen, string expected)
	{
		var transport = new LoopbackTransport();
		await using var app = await Start(transport, listen);

		Assert.Equal([IPEndPoint.Parse(expected)], transport.Requested);
		var url = new Uri(Assert.Single(app.Urls));
		Assert.Equal(Uri.UriSchemeHttps, url.Scheme);
		Assert.Equal(HttpStatusCode.OK, (await Get(url, "/api/v1/status")).Status);
		await Assert.ThrowsAsync<HttpRequestException>(() => Get(new UriBuilder(url) { Scheme = "http" }.Uri, "/api/v1/status"));
	}

	[Theory]
	[InlineData("--urls=http://0.0.0.0:0")]
	[InlineData("--http_ports=0")]
	[InlineData("--Kestrel:Endpoints:Open:Url=http://0.0.0.0:0")]
	public async Task PlainHttpCannotBeAdded(string argument)
	{
		var transport = new LoopbackTransport();
		await using var app = await Start(transport, "0.0.0.0:5443", arguments: argument);

		Assert.Single(transport.Requested);
		Assert.Equal(Uri.UriSchemeHttps, new Uri(Assert.Single(app.Urls)).Scheme);
	}

	[Fact]
	public async Task RequestsNeedATokenOverHttpsToo()
	{
		await using var app = await Start(new LoopbackTransport(), "0.0.0.0:5443");

		Assert.Equal(HttpStatusCode.Unauthorized, (await Get(new Uri(app.Urls.Single()), "/api/v1/bots")).Status);
	}

	[Fact]
	public async Task CertificateIsCreatedOnFirstStartForTenYears()
	{
		await using var app = await Start(new LoopbackTransport(), "0.0.0.0:5443");

		var certificate = (await Get(new Uri(app.Urls.Single()), "/api/v1/status")).Certificate!;
		Assert.Equal(new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc), certificate.NotBefore.ToUniversalTime());
		Assert.Equal(new DateTime(2036, 11, 25, 12, 0, 0, DateTimeKind.Utc), certificate.NotAfter.ToUniversalTime());
		Assert.Equal(certificate.SubjectName.RawData, certificate.IssuerName.RawData);
	}

	[Fact]
	public async Task CertificateStaysTheSameAfterARestart()
	{
		// Network access may be turned on later, so the certificate already exists before.
		StartServer().Dispose();
		var created = Assert.Single(Directory.GetFiles(Path.Combine(DataDirectory, "secrets")));
		var content = await File.ReadAllBytesAsync(created, TestContext.Current.CancellationToken);
		var first = await CertificateOfOneRun();
		Clock.Advance(TimeSpan.FromDays(1));

		var second = await CertificateOfOneRun();

		Assert.Equal(first, second);
		Assert.Equal(content, await File.ReadAllBytesAsync(created, TestContext.Current.CancellationToken));

		async Task<byte[]> CertificateOfOneRun()
		{
			await using var app = await Start(new LoopbackTransport(), "0.0.0.0:5443");
			return (await Get(new Uri(app.Urls.Single()), "/api/v1/status")).Certificate!.RawData;
		}
	}

	[Fact]
	public async Task CertificateAndKeyAreOnlyInAPrivateFileInTheSecretsFolder()
	{
		StartServer();

		var file = Assert.Single(Directory.GetFiles(Path.Combine(DataDirectory, "secrets")));
		using var certificate = X509CertificateLoader.LoadPkcs12FromFile(file, null, X509KeyStorageFlags.Exportable);
		Assert.True(certificate.HasPrivateKey);
		var key = certificate.GetECDsaPrivateKey()!.ExportParameters(includePrivateParameters: true).D!;
		var database = await File.ReadAllBytesAsync(Path.Combine(DataDirectory, "fossegrim.db"), TestContext.Current.CancellationToken);
		Assert.Equal(-1, database.AsSpan().IndexOf(key));
		if (!OperatingSystem.IsWindows())
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
	}

	[Fact]
	public async Task DamagedCertificateIsNotReplacedSilently()
	{
		StartServer().Dispose();
		var file = Assert.Single(Directory.GetFiles(Path.Combine(DataDirectory, "secrets")));
		await File.WriteAllTextAsync(file, "damaged", TestContext.Current.CancellationToken);

		// Not an address of this machine, so that nothing is opened should the server start after all.
		var run = await CommandRun.Start(["--data-dir", DataDirectory, "--listen", "192.0.2.1:5443"], Clock);

		Assert.Equal(1, run.ExitCode);
		Assert.Contains(file, run.Error);
		Assert.Equal("damaged", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task LinkContainsTheFingerprintOfTheCertificate()
	{
		using var output = new StringWriter();
		await using var app = await Start(new LoopbackTransport(), "192.0.2.1:5443", output);

		var certificate = (await Get(new Uri(app.Urls.Single()), "/api/v1/status")).Certificate!;
		var fingerprint = Convert.ToHexStringLower(SHA256.HashData(certificate.RawData));
		Assert.Matches($@"\sfossegrim://192\.0\.2\.1:5443/pair\?code={InMemoryServer.CodeIn(output.ToString())}&fp=sha256:{fingerprint}\s", output.ToString());
	}

	[Fact]
	public async Task LinkOfThePairCommandIsForTheRunningServer()
	{
		using var output = new StringWriter();
		await using var app = await Start(new LoopbackTransport(), "192.0.2.1:6000", output, "bot.example.net");

		var run = await CommandRun.Start(["pair", "--data-dir", DataDirectory], Clock);

		Assert.Contains("fossegrim://bot.example.net:6000/pair?code=", run.Output);
		Assert.Equal(FingerprintIn(output.ToString()), FingerprintIn(run.Output));
		Assert.Matches("^[0-9a-f]{64}$", FingerprintIn(run.Output));
	}

	[Fact]
	public async Task PairCommandCanUseAnotherPublicAddress()
	{
		await using var app = await Start(new LoopbackTransport(), "192.0.2.1:6000", publicAddress: "bot.example.net");

		var run = await CommandRun.Start(["pair", "--public-address", "other.example.net", "--data-dir", DataDirectory], Clock);

		Assert.Contains("fossegrim://other.example.net:6000/pair?code=", run.Output);
	}

	[Theory]
	[InlineData("0.0.0.0:5443", null, "192.0.2.7:5443")]
	[InlineData("[::]:5443", null, "192.0.2.7:5443")]
	[InlineData("192.0.2.1:5443", null, "192.0.2.1:5443")]
	[InlineData("[2001:db8::1]:5443", null, "[2001:db8::1]:5443")]
	[InlineData("0.0.0.0:5443", "bot.example.net", "bot.example.net:5443")]
	[InlineData("0.0.0.0:6000", "198.51.100.9", "198.51.100.9:6000")]
	[InlineData("0.0.0.0:5443", "2001:db8::2", "[2001:db8::2]:5443")]
	[InlineData("0.0.0.0:5443", "[2001:db8::2]", "[2001:db8::2]:5443")]
	public void LinkContainsTheAddressForOtherMachines(string listen, string? publicAddress, string expected)
	{
		var server = StartServer(listen, publicAddress);

		Assert.Matches($@"\sfossegrim://{Regex.Escape(expected)}/pair\?code=[^&\s]+&fp=sha256:[0-9a-f]{{64}}\s", server.Output);
	}

	[Theory]
	[InlineData("bot.example.net:5443")]
	[InlineData("https://bot.example.net")]
	[InlineData("bot.example.net/pair")]
	[InlineData("[2001:db8::2]:5443")]
	[InlineData("5443")]
	[InlineData("a b")]
	public async Task PublicAddressIsOnlyAHost(string publicAddress)
	{
		var run = await CommandRun.Start(["--data-dir", DataDirectory, "--public-address", publicAddress], Clock);

		Assert.Equal(1, run.ExitCode);
		Assert.Contains(publicAddress, run.Error);
	}

	[Fact]
	public async Task NetworkAccessTurnedOnInTheSettingsTakesEffectAfterARestart()
	{
		var transport = new LoopbackTransport();
		await using (var app = await Start(transport, listen: ""))
		{
			Assert.Equal("http", new Uri(app.Urls.Single()).Scheme);
			await TurnNetworkAccess(on: true);
			Assert.Equal(HttpStatusCode.OK, (await Get(new Uri(app.Urls.Single()), "/api/v1/status")).Status);
		}
		Assert.Equal([new IPEndPoint(IPAddress.Loopback, 5443)], transport.Requested);

		transport = new LoopbackTransport();
		await using (var app = await Start(transport, listen: ""))
		{
			Assert.Equal("https", new Uri(app.Urls.Single()).Scheme);
			await TurnNetworkAccess(on: false);
		}
		Assert.Equal([new IPEndPoint(IPAddress.Any, 5443)], transport.Requested);

		transport = new LoopbackTransport();
		await using (var app = await Start(transport, listen: ""))
			Assert.Equal("http", new Uri(app.Urls.Single()).Scheme);
		Assert.Equal([new IPEndPoint(IPAddress.Loopback, 5443)], transport.Requested);
	}

	[Theory]
	[InlineData(true, "127.0.0.1:6000", "http")]
	[InlineData(false, "0.0.0.0:6000", "https")]
	public async Task ListenOptionIsStrongerThanTheSetting(bool setting, string listen, string scheme)
	{
		await TurnNetworkAccess(setting);
		var transport = new LoopbackTransport();

		await using var app = await Start(transport, listen);

		Assert.Equal([IPEndPoint.Parse(listen)], transport.Requested);
		Assert.Equal(scheme, new Uri(app.Urls.Single()).Scheme);
	}

	private async Task TurnNetworkAccess(bool on)
	{
		using var server = StartServer();
		using var owner = await PairOwner(server);
		using var response = await owner.PutAsJsonAsync("/api/v1/server/settings",
			new { networkAccess = new { enabled = on } }, TestContext.Current.CancellationToken);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	private static string FingerprintIn(string output) => Regex.Match(output, "&fp=sha256:([^&\\s]+)").Groups[1].Value;

	private async Task<WebApplication> Start(
		LoopbackTransport transport, string listen, TextWriter? output = null, string publicAddress = "", params string[] arguments)
	{
		var app = ServerProgram.CreateApp(
			[
				$"--Fossegrim:DataDir={DataDirectory}",
				$"--Fossegrim:Listen={listen}",
				$"--Fossegrim:PublicAddress={publicAddress}",
				.. arguments,
			],
			output ?? TextWriter.Null,
			services =>
			{
				services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock));
				services.Replace(ServiceDescriptor.Singleton<IConnectionListenerFactory>(transport));
			});
		ServerProgram.Prepare(app);
		await app.StartAsync(TestContext.Current.CancellationToken);
		return app;
	}

	/// <summary>A request like the app sends it: it accepts the certificate and looks at it.</summary>
	private static async Task<(HttpStatusCode Status, X509Certificate2? Certificate)> Get(Uri server, string path)
	{
		X509Certificate2? certificate = null;
		using var handler = new HttpClientHandler();
		handler.ServerCertificateCustomValidationCallback = (_, presented, _, _) =>
		{
			certificate = presented is null ? null : X509CertificateLoader.LoadCertificate(presented.RawData);
			return true;
		};
		using var client = new HttpClient(handler);
		using var response = await client.GetAsync(new Uri(server, path), TestContext.Current.CancellationToken);
		return (response.StatusCode, certificate);
	}
}
