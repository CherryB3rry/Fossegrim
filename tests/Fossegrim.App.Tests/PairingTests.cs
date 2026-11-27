using System.Text.RegularExpressions;
using Fossegrim.App.Bots;
using Fossegrim.App.Pairing;
using Fossegrim.Contracts;

namespace Fossegrim.App.Tests;

public sealed class PairingTests : AppTest
{
	[Fact]
	public async Task PastedLinkPairsTheDevice()
	{
		var server = await StartServer();
		var app = await StartApp();

		await PairWithLink(app, server.Link);

		Assert.IsType<BotListViewModel>(app.Read(() => app.Main.Page));
		Assert.Equal(SetupState.Paired, await server.Setup());
	}

	[Fact]
	public async Task LinkOfAServerOnThisMachinePairsWithoutCertificate()
	{
		var server = await StartServer(networkAccess: false);
		var app = await StartApp();

		Assert.DoesNotContain("fp=", server.Link);
		await PairWithLink(app, server.Link);

		Assert.IsType<BotListViewModel>(app.Read(() => app.Main.Page));
		Assert.Equal(SetupState.Paired, await server.Setup());
	}

	[Fact]
	public async Task ServerWithAnotherCertificateThanTheLinkIsNotPaired()
	{
		var server = await StartServer();
		var app = await StartApp();
		var otherFingerprint = new string('0', 64);

		await PairWithLink(app, Regex.Replace(server.Link, "fp=sha256:[0-9a-f]+", $"fp=sha256:{otherFingerprint}"));

		Assert.Equal(PairingProblem.CertificateMismatch, app.Read(() => app.Pairing.Problem));
		Assert.Equal(SetupState.NotPaired, await server.Setup());
		Assert.Empty(KeyStore.Secrets);
	}

	[Fact]
	public async Task WrongCodeIsShown()
	{
		var server = await StartServer();
		var app = await StartApp();

		await PairWithLink(app, Regex.Replace(server.Link, "code=[^&]+", "code=AAAA-AAAA"));

		Assert.Equal(PairingProblem.CodeRefused, app.Read(() => app.Pairing.Problem));
		Assert.NotNull(app.Read(() => app.Pairing.ProblemText));
	}

	[Fact]
	public async Task TypedAddressShowsTheStartOfTheFingerprintToCompareBeforePairing()
	{
		var server = await StartServer();
		var app = await StartApp();
		var printed = Regex.Match(server.PrintedLink, "fp=sha256:([0-9a-f]+)").Groups[1].Value;

		app.Read(() => app.Pairing.Address = $"127.0.0.1:{server.Address.Port}");
		await app.Do(() => app.Pairing.CheckAddressCommand.ExecuteAsync(null));

		Assert.Equal(printed[..16], app.Read(() => app.Pairing.FingerprintToCompare));
		Assert.Equal(SetupState.NotPaired, await server.Setup());

		app.Read(() => app.Pairing.Code = Regex.Match(server.PrintedLink, "code=([^&]+)").Groups[1].Value);
		await app.Do(() => app.Pairing.PairWithCodeCommand.ExecuteAsync(null));

		Assert.IsType<BotListViewModel>(app.Read(() => app.Main.Page));
		Assert.Equal(SetupState.Paired, await server.Setup());
	}

	[Fact]
	public async Task ChangedAddressHasToBeCheckedAgain()
	{
		var server = await StartServer();
		var app = await StartApp();
		app.Read(() => app.Pairing.Address = $"127.0.0.1:{server.Address.Port}");
		await app.Do(() => app.Pairing.CheckAddressCommand.ExecuteAsync(null));

		app.Read(() => app.Pairing.Address = "192.0.2.1:5443");

		Assert.Null(app.Read(() => app.Pairing.FingerprintToCompare));
	}

	[Fact]
	public async Task TypedAddressOfAServerOnThisMachineNeedsNoFingerprint()
	{
		var server = await StartServer(networkAccess: false);
		var app = await StartApp();

		app.Read(() => app.Pairing.Address = $"127.0.0.1:{server.Address.Port}");
		await app.Do(() => app.Pairing.CheckAddressCommand.ExecuteAsync(null));

		Assert.True(app.Read(() => app.Pairing.IsLocalServer));
		Assert.Null(app.Read(() => app.Pairing.FingerprintToCompare));
	}

	private static async Task PairWithLink(TestApp app, string link)
	{
		app.Read(() => app.Pairing.Link = link);
		await app.Do(() => app.Pairing.PairWithLinkCommand.ExecuteAsync(null));
	}
}
