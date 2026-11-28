namespace Fossegrim.Server.Tests;

/// <summary>
/// For what the server does on its own: asks again until the answer is as expected. The test fails when it is not within
/// <see cref="Patience"/>.
/// </summary>
internal static class Eventually
{
	public static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	/// <returns>The first answer for which the condition holds.</returns>
	public static async Task<T> Until<T>(Func<Task<T>> ask, Func<T, bool> condition)
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		patience.CancelAfter(Patience);
		while (true)
		{
			var answer = await ask();
			if (condition(answer))
				return answer;
			await Task.Delay(5, patience.Token);
		}
	}

	public static Task Until(Func<Task<bool>> condition) => Until(condition, holds => holds);
}
