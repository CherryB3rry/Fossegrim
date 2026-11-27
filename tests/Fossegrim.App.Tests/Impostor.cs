using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Fossegrim.App.Tests;

/// <summary>Poses as the server with a certificate of its own, and keeps whatever a client sends it over TLS.</summary>
internal sealed class Impostor : IAsyncDisposable
{
	private readonly TcpListener listener = new(IPAddress.Loopback, 0);
	private readonly X509Certificate2 certificate;
	private readonly CancellationTokenSource stop = new();
	private readonly Task accepting;
	private readonly StringBuilder received = new();

	public Impostor()
	{
		using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		var request = new CertificateRequest("CN=Fossegrim", key, HashAlgorithmName.SHA256);
		using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
		certificate = X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), null);
		listener.Start();
		accepting = Accept();
	}

	public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

	/// <summary>How many clients completed the TLS handshake with it.</summary>
	public int Handshakes { get; private set; }

	/// <summary>Everything clients sent over TLS.</summary>
	public string Received
	{
		get
		{
			lock (received)
				return received.ToString();
		}
	}

	public async ValueTask DisposeAsync()
	{
		await stop.CancelAsync();
		listener.Stop();
		await accepting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		certificate.Dispose();
		stop.Dispose();
	}

	private async Task Accept()
	{
		while (!stop.IsCancellationRequested)
			_ = Serve(await listener.AcceptTcpClientAsync(stop.Token));
	}

	private async Task Serve(TcpClient client)
	{
		using (client)
		{
			try
			{
				await using var tls = new SslStream(client.GetStream());
				await tls.AuthenticateAsServerAsync(certificate);
				Handshakes++;
				var buffer = new byte[4096];
				int read;
				while ((read = await tls.ReadAsync(buffer, stop.Token)) > 0)
					lock (received)
						received.Append(Encoding.UTF8.GetString(buffer, 0, read));
			}
			catch (Exception e) when (e is IOException or System.Security.Authentication.AuthenticationException
				or OperationCanceledException)
			{
			}
		}
	}
}
