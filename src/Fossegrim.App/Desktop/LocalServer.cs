using System.Net;
using System.Net.Sockets;
using Fossegrim.App.Connection;
using Fossegrim.App.Texts;

namespace Fossegrim.App.Desktop;

/// <summary>
/// The server on this machine that the app runs for its user: started when none runs, and left running when the app
/// closes. On every start it writes a pairing link for a new Owner into its data directory, which only this user can
/// read.
/// </summary>
internal sealed class LocalServer(DesktopEnvironment environment)
{
	private static readonly TimeSpan StartPatience = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan LinkPatience = TimeSpan.FromSeconds(15);
	private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(50);

	private string OwnerLinkFile => Path.Combine(environment.DataDirectory, "owner-pairing-link");

	/// <summary>Whether the app reaches this server at that address.</summary>
	public bool Serves(ServerEndpoint server) => ServerEndpoint.IsLoopback(server.Host) && server.Port == environment.Port;

	/// <summary>Whether something listens on the port of the server.</summary>
	public async Task<bool> IsRunning(CancellationToken cancellationToken)
	{
		using var tcp = new TcpClient();
		try
		{
			await tcp.ConnectAsync(IPAddress.Loopback, environment.Port, cancellationToken);
			return true;
		}
		catch (SocketException)
		{
			return false;
		}
	}

	/// <summary>Starts the server unless it runs already, and waits until it is reachable.</summary>
	/// <exception cref="LocalServerException"/>
	public async Task EnsureRunning(CancellationToken cancellationToken)
	{
		if (await IsRunning(cancellationToken))
			return;
		// A link of an earlier start; the new server writes its own.
		ForgetOwnerLink();
		var started = environment.Launcher.Start(environment.DataDirectory);
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		patience.CancelAfter(StartPatience);
		try
		{
			while (!await IsRunning(patience.Token))
			{
				if (started.ExitCode is { } exitCode)
					throw new LocalServerException(string.Format(AppTexts.Culture, AppTexts.DesktopServerEnded, exitCode,
						Path.Combine(environment.DataDirectory, "logs")));
				await Task.Delay(Poll, patience.Token);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw new LocalServerException(AppTexts.DesktopServerNotReachable);
		}
	}

	/// <summary>Waits until the server no longer listens, after it was told to stop.</summary>
	/// <exception cref="LocalServerException"/>
	public async Task WaitUntilStopped(CancellationToken cancellationToken)
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		patience.CancelAfter(StartPatience);
		try
		{
			while (await IsRunning(patience.Token))
				await Task.Delay(Poll, patience.Token);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw new LocalServerException(AppTexts.DesktopServerStillRunning);
		}
	}

	/// <summary>The pairing link the server wrote on its start; <c>null</c> when there is none, or none in time.</summary>
	public async Task<PairingLink?> OwnerLink(CancellationToken cancellationToken)
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		patience.CancelAfter(LinkPatience);
		try
		{
			while (true)
			{
				if (ReadOwnerLink() is { } link && Serves(link.Server))
					return link;
				await Task.Delay(Poll, patience.Token);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return null;
		}
	}

	/// <summary>Deletes the pairing link, which is not needed once the app is paired.</summary>
	public void ForgetOwnerLink()
	{
		try
		{
			File.Delete(OwnerLinkFile);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			// The server replaces it on its next start; the code in it expires anyway.
		}
	}

	private PairingLink? ReadOwnerLink()
	{
		try
		{
			return File.Exists(OwnerLinkFile) && PairingLink.TryParse(File.ReadAllText(OwnerLinkFile), out var link) ? link : null;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}
}
