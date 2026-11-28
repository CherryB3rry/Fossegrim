using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using Fossegrim.App.Connection;

namespace Fossegrim.App.Pairing;

/// <summary>Exchanges a pairing code for a device token, only with the server of the expected certificate.</summary>
/// <param name="time">The clock by which it stops waiting for a server.</param>
internal sealed class Pairer(string deviceName, TimeProvider time)
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

	/// <exception cref="PairingException"/>
	public async Task<PairedServer> Pair(ServerEndpoint server, string code, CancellationToken cancellationToken)
	{
		var pin = new CertificatePin(server.Pin);
		using var api = new ServerApi(server, pin, token: null);
		try
		{
			var paired = await api.Pair(code.Trim(), deviceName, cancellationToken);
			return new PairedServer(server, paired.DeviceId, paired.Role, paired.Token);
		}
		catch (HttpRequestException e) when (pin.Refused)
		{
			throw new PairingException(PairingProblem.CertificateMismatch, inner: e);
		}
		catch (HttpRequestException e)
		{
			throw new PairingException(PairingProblem.Unreachable, inner: e);
		}
		catch (TaskCanceledException e) when (!cancellationToken.IsCancellationRequested)
		{
			throw new PairingException(PairingProblem.Unreachable, inner: e);
		}
		catch (ServerProblemException e)
		{
			throw e.Status switch
			{
				HttpStatusCode.Forbidden => new PairingException(PairingProblem.CodeRefused, e.Detail, e),
				HttpStatusCode.TooManyRequests => new PairingException(PairingProblem.Paused, e.Detail, e),
				_ => new PairingException(PairingProblem.Rejected, e.Detail, e),
			};
		}
	}

	/// <summary>
	/// The server at a typed address, with the certificate it presents now. Only its fingerprint is looked at; nothing
	/// is sent. A server on this machine without network access speaks plain HTTP and has no certificate.
	/// </summary>
	/// <exception cref="PairingException"/>
	public async Task<ServerEndpoint> Inspect(string host, int port, CancellationToken cancellationToken)
	{
		using var timeout = new CancellationTokenSource(Patience, time);
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
		X509Certificate? presented = null;
		try
		{
			using var tcp = new TcpClient();
			await tcp.ConnectAsync(host.Trim('[', ']'), port, patience.Token);
			await using var tls = new SslStream(tcp.GetStream());
			await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
			{
				TargetHost = host.Trim('[', ']'),
				RemoteCertificateValidationCallback = (_, certificate, _, _) =>
				{
					presented = certificate is null ? null : X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
					return presented is not null;
				},
			}, patience.Token);
		}
		catch (Exception e) when (e is IOException or System.Security.Authentication.AuthenticationException
			&& ServerEndpoint.IsLoopback(host))
		{
			// No TLS: the server listens on this machine only.
			return ServerEndpoint.Local(host, port);
		}
		catch (Exception e) when (e is SocketException or IOException or System.Security.Authentication.AuthenticationException
			|| (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			throw new PairingException(PairingProblem.Unreachable, inner: e);
		}
		return ServerEndpoint.Pinned(host, port, Fingerprint.Of(presented!));
	}
}
