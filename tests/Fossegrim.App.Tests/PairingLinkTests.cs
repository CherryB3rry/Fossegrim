using Fossegrim.App.Connection;

namespace Fossegrim.App.Tests;

public sealed class PairingLinkTests
{
	private const string Fp = "sha256:3b9c41a277de0f15aa00bb11cc22dd33ee44ff5566778899aabbccddeeff0011";

	[Theory]
	[InlineData("fossegrim://bot.example.net:5443/pair?code=K7QM-4XPA&fp=" + Fp, "https://bot.example.net:5443/")]
	[InlineData("  fossegrim://bot.example.net/pair?code=K7QM-4XPA&fp=" + Fp + "\n", "https://bot.example.net:5443/")]
	[InlineData("fossegrim://[2001:db8::2]:6000/pair?code=K7QM-4XPA&fp=" + Fp, "https://[2001:db8::2]:6000/")]
	[InlineData("fossegrim://127.0.0.1:5443/pair?code=K7QM-4XPA", "http://127.0.0.1:5443/")]
	[InlineData("fossegrim://[::1]:5443/pair?code=K7QM-4XPA", "http://[::1]:5443/")]
	public void LinkNamesServerCodeAndCertificate(string text, string address)
	{
		Assert.True(PairingLink.TryParse(text, out var link));

		Assert.Equal(new Uri(address), link.Server.BaseAddress);
		Assert.Equal("K7QM-4XPA", link.Code);
		Assert.Equal(text.Contains("fp=") ? Fp : null, link.Server.Pin?.ToString());
	}

	[Theory]
	[InlineData("fossegrim://bot.example.net:5443/pair?code=K7QM-4XPA")]
	[InlineData("fossegrim://bot.example.net:5443/pair?code=K7QM-4XPA&fp=sha256:3b9c41")]
	[InlineData("fossegrim://bot.example.net:5443/pair?code=K7QM-4XPA&fp=md5:3b9c41a277de0f15aa00bb11cc22dd33")]
	[InlineData("fossegrim://bot.example.net:5443/pair?fp=" + Fp)]
	[InlineData("fossegrim://bot.example.net:5443/other?code=K7QM-4XPA&fp=" + Fp)]
	[InlineData("https://bot.example.net:5443/pair?code=K7QM-4XPA&fp=" + Fp)]
	[InlineData("fossegrim://user@bot.example.net:5443/pair?code=K7QM-4XPA&fp=" + Fp)]
	[InlineData("K7QM-4XPA")]
	[InlineData("")]
	public void OtherTextIsNoLink(string text) => Assert.False(PairingLink.TryParse(text, out _));
}
