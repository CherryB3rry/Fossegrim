namespace Fossegrim.App.Pairing;

public enum PairingProblem
{
	InvalidLink,
	InvalidAddress,

	/// <summary>The server presented another certificate than the link or the check named. Nothing was sent to it.</summary>
	CertificateMismatch,

	Unreachable,

	/// <summary>The code is wrong, already used or no longer valid.</summary>
	CodeRefused,

	/// <summary>Too many wrong codes; the server takes none for a moment.</summary>
	Paused,

	/// <summary>The server did not take the request, and says why.</summary>
	Rejected,

	/// <summary>Paired, but the token could not be stored.</summary>
	TokenNotStored,
}

public sealed class PairingException(PairingProblem problem, string? detail = null, Exception? inner = null)
	: Exception(detail ?? problem.ToString(), inner)
{
	public PairingProblem Problem { get; } = problem;

	/// <summary>What the server said, in English.</summary>
	public string? Detail { get; } = detail;
}
