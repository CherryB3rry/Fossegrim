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
/// <param name="time">The clock by which it waits for the server and stops waiting.</param>
internal sealed class LocalServer(DesktopEnvironment environment, TimeProvider time)
{
	private static readonly TimeSpan StartPatience = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan LinkPatience = TimeSpan.FromSeconds(15);
	private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(50);

	/// <summary>The server this app started last; <c>null</c> while it has started none.</summary>
	private IStartedServer? started;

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
	/// <returns>Whether it was started now.</returns>
	/// <exception cref="LocalServerException"/>
	public async Task<bool> EnsureRunning(CancellationToken cancellationToken)
	{
		if (await IsRunning(cancellationToken))
			return false;
		// A link of an earlier start; the new server writes its own.
		DeleteOwnerLink();
		var server = started = environment.Launcher.Start(environment.DataDirectory);
		using var timeout = new CancellationTokenSource(StartPatience, time);
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
		try
		{
			while (!await IsRunning(patience.Token))
			{
				if (server.Exited.IsCompleted)
					throw new LocalServerException(string.Format(AppTexts.Culture, AppTexts.DesktopServerEnded,
						await server.Exited, Path.Combine(environment.DataDirectory, "logs")));
				await Task.WhenAny(Task.Delay(Poll, time, patience.Token), server.Exited);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw new LocalServerException(AppTexts.DesktopServerNotReachable);
		}
		return true;
	}

	/// <summary>
	/// Waits until the server no longer listens, after it was told to stop: until it has ended, if this app started it.
	/// </summary>
	/// <exception cref="LocalServerException"/>
	public async Task WaitUntilStopped(CancellationToken cancellationToken)
	{
		using var timeout = new CancellationTokenSource(StartPatience, time);
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
		try
		{
			if (started is { } server)
				await server.Exited.WaitAsync(patience.Token);
			while (await IsRunning(patience.Token))
				await Task.Delay(Poll, time, patience.Token);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw new LocalServerException(AppTexts.DesktopServerStillRunning);
		}
	}

	/// <summary>
	/// Reads the pairing link the server wrote on its start, and deletes it whatever it holds, so that it never stays
	/// on the disk.
	/// </summary>
	/// <param name="wait">Whether to wait a while for a server that has just started to write it.</param>
	/// <returns><c>null</c> when there is none, or none in time.</returns>
	public async Task<PairingLink?> TakeOwnerLink(bool wait, CancellationToken cancellationToken)
	{
		using var timeout = new CancellationTokenSource(LinkPatience, time);
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
		try
		{
			while (true)
			{
				if (ReadOwnerLink() is { } link)
					return Serves(link.Server) ? link : null;
				if (!wait)
					return null;
				await Task.Delay(Poll, time, patience.Token);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return null;
		}
		finally
		{
			DeleteOwnerLink();
		}
	}

	private void DeleteOwnerLink()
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
