using Fossegrim.App.Bots;
using Fossegrim.App.Pairing;
using Fossegrim.Contracts;

namespace Fossegrim.App.Tests;

public sealed class PinningTests : AppTest
{
	[Fact]
	public async Task ServerWithAnotherCertificateIsRefusedWithoutSendingTheToken()
	{
		var server = await StartServer();
		await using var network = new TcpRelay(server.Address.Port);
		await using var impostor = new Impostor();
		await PairAndClose(server.LinkTo(network.Port));
		network.Target = impostor.Port;

		var app = await StartApp();

		await app.Shows(() => app.BotList.State, state => state == LinkState.CertificateRefused);
		Assert.DoesNotContain(Token, impostor.Received);
		Assert.Equal("", impostor.Received);
	}

	[Fact]
	public async Task ServerThatChangesItsCertificateWhileConnectedIsRefused()
	{
		var server = await StartServer();
		await using var network = new TcpRelay(server.Address.Port);
		await using var impostor = new Impostor();
		await PairAndClose(server.LinkTo(network.Port));
		await server.CreateConnectedBot(Token);
		var app = await StartApp();
		await app.Shows(() => app.BotList.Bots.SingleOrDefault()?.State, state => state == ConnectionState.Connected);

		network.Target = impostor.Port;
		network.Drop();

		await app.Shows(() => app.BotList.State, state => state == LinkState.CertificateRefused);
		Assert.Equal("", impostor.Received);
	}

	[Fact]
	public async Task RefusedServerCanBePairedAgain()
	{
		var server = await StartServer();
		await using var network = new TcpRelay(server.Address.Port);
		await using var impostor = new Impostor();
		await PairAndClose(server.LinkTo(network.Port));
		network.Target = impostor.Port;
		var app = await StartApp();
		await app.Shows(() => app.BotList.State, state => state == LinkState.CertificateRefused);

		await app.Do(() => { app.BotList.PairAgainCommand.Execute(null); return Task.CompletedTask; });

		Assert.IsType<PairingViewModel>(app.Read(() => app.Main.Page));
	}
}
