using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace Fossegrim.App.Connection;

/// <summary>
/// Accepts only the certificate of the fingerprint that was pinned when pairing, whatever any authority says about it.
/// Remembers whether it refused one, so that a failed connection can tell why.
/// </summary>
internal sealed class CertificatePin(Fingerprint? expected)
{
	private volatile bool refused;

	/// <summary>Whether a server presented another certificate since the last <see cref="Reset"/>.</summary>
	public bool Refused => refused;

	public void Reset() => refused = false;

	public bool Check(X509Certificate? certificate)
	{
		if (expected is not null && certificate is not null && Fingerprint.Of(certificate) == expected)
			return true;
		refused = true;
		return false;
	}

	public RemoteCertificateValidationCallback Callback => (_, certificate, _, _) => Check(certificate);
}
