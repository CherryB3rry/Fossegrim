using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Fossegrim.Core.Devices;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Fossegrim.Server.Authentication;

/// <summary>Authenticates a request by the device token in <c>Authorization: Bearer</c>.</summary>
internal sealed class DeviceTokenHandler(
	IOptionsMonitor<AuthenticationSchemeOptions> options,
	ILoggerFactory logger,
	UrlEncoder encoder,
	PairedDevices devices) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
	public const string SchemeName = "Bearer";

	protected override Task<AuthenticateResult> HandleAuthenticateAsync()
	{
		if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header)
			|| !SchemeName.Equals(header.Scheme, StringComparison.OrdinalIgnoreCase)
			|| header.Parameter is not { Length: > 0 } token)
			return Task.FromResult(AuthenticateResult.NoResult());

		if (devices.FindByTokenHash(DeviceToken.Hash(token)) is not { } device)
			return Task.FromResult(AuthenticateResult.Fail("Unknown device token"));

		var identity = new ClaimsIdentity(
			[
				new Claim(ClaimTypes.NameIdentifier, device.Id.ToString()),
				new Claim(ClaimTypes.Name, device.Name),
				new Claim(ClaimTypes.Role, device.Role.ToString()),
			],
			Scheme.Name);
		return Task.FromResult(AuthenticateResult.Success(
			new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
	}

	protected override Task HandleChallengeAsync(AuthenticationProperties properties)
	{
		Response.Headers.WWWAuthenticate = SchemeName;
		return base.HandleChallengeAsync(properties);
	}
}
