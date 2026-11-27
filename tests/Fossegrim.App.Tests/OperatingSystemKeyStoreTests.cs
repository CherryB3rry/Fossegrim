using Fossegrim.App.Secrets;

namespace Fossegrim.App.Tests;

/// <summary>
/// The key store of the machine that runs the test. Run by hand, since it needs a desktop session, may ask the user to
/// unlock the key store, and writes into it for a moment.
/// </summary>
public sealed class OperatingSystemKeyStoreTests
{
	[Fact(Explicit = true)]
	public void KeepsATokenUntilItIsDeleted()
	{
		var store = OperatingSystemKeyStore.OfThisMachine()!;
		var account = $"test-{Guid.NewGuid()}";
		try
		{
			Assert.Null(store.Read(account));

			store.Write(account, "first token");
			store.Write(account, "second token");

			Assert.Equal("second token", store.Read(account));
		}
		finally
		{
			store.Delete(account);
		}
		Assert.Null(store.Read(account));
		store.Delete(account);
	}
}
