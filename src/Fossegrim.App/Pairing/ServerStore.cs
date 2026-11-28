using System.Text.Json;
using Fossegrim.App.Connection;
using Fossegrim.App.Secrets;
using Fossegrim.Contracts;

namespace Fossegrim.App.Pairing;

/// <summary>
/// Remembers the server this device is paired with: address, pinned certificate and device in a file of the app,
/// the token in the key store.
/// </summary>
internal sealed class ServerStore(string directory, TokenStore tokens)
{
	private string File => Path.Combine(directory, "server.json");

	/// <summary>Replaces the server paired before, whose token is forgotten.</summary>
	/// <exception cref="KeyStoreUnavailableException"/>
	public TokenLocation Save(PairedServer server)
	{
		var before = ReadFile();
		var location = tokens.Save(Account(server.DeviceId), server.Token);
		PrivateFile.Write(File, JsonSerializer.Serialize(new Saved(
			server.Server.BaseAddress.AbsoluteUri, server.Server.Pin?.ToString(), server.DeviceId, server.Role),
			JsonSerializerOptions.Web));
		if (before is not null && before.DeviceId != server.DeviceId)
			tokens.Delete(Account(before.DeviceId));
		return location;
	}

	/// <summary>Forgets the server and the token of the device, if this device is still paired with it.</summary>
	public void Forget(PairedServer server)
	{
		tokens.Delete(Account(server.DeviceId));
		if (ReadFile() is { } saved && saved.DeviceId == server.DeviceId)
			System.IO.File.Delete(File);
	}

	/// <returns><c>null</c> when this device is not paired, or its token is gone.</returns>
	public PairedServer? Load()
	{
		if (ReadFile() is not { } saved || Endpoint(saved) is not { } server)
			return null;
		return tokens.Load(Account(saved.DeviceId)) is { } token ? new PairedServer(server, saved.DeviceId, saved.Role, token) : null;
	}

	private Saved? ReadFile()
	{
		try
		{
			return System.IO.File.Exists(File)
				? JsonSerializer.Deserialize<Saved>(System.IO.File.ReadAllText(File), JsonSerializerOptions.Web)
				: null;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static ServerEndpoint? Endpoint(Saved saved)
	{
		if (!Uri.TryCreate(saved.Address, UriKind.Absolute, out var address))
			return null;
		var host = address.HostNameType == UriHostNameType.IPv6 ? $"[{address.DnsSafeHost}]" : address.Host;
		if (Fingerprint.TryParse(saved.Fingerprint, out var pin) && address.Scheme == Uri.UriSchemeHttps)
			return ServerEndpoint.Pinned(host, address.Port, pin);
		return saved.Fingerprint is null && address.Scheme == Uri.UriSchemeHttp && ServerEndpoint.IsLoopback(host)
			? ServerEndpoint.Local(host, address.Port)
			: null;
	}

	private static string Account(Guid device) => $"device-{device}";

	private sealed record Saved(string Address, string? Fingerprint, Guid DeviceId, DeviceRole Role);
}
