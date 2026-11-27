namespace Fossegrim.TeamSpeak.Tests;

public sealed class LoudnessTests
{
	[Theory]
	[InlineData(-5, 0)]
	[InlineData(0, 0)]
	[InlineData(100, 1)]
	[InlineData(150, 1)]
	public void EndsAreSilenceAndTheSourceAsItIs(int volume, float factor) => Assert.Equal(factor, Loudness.FactorOf(volume));

	[Fact]
	public void HalfVolumeIsAbout20DecibelsQuieter() => Assert.Equal(0.09, Loudness.FactorOf(50), 0.01);

	[Fact]
	public void EveryStepIsLouderThanTheOneBefore()
	{
		var factors = Enumerable.Range(0, 101).Select(Loudness.FactorOf).ToList();

		Assert.All(factors.Zip(factors.Skip(1)), pair => Assert.True(pair.Second > pair.First));
	}
}
