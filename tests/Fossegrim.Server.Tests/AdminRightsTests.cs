using Fossegrim.Server.Installation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fossegrim.Server.Tests;

public sealed class AdminRightsTests : ServerTest
{
	[Fact]
	public async Task ServerDoesNotStartWithAdminRights()
	{
		var system = new FakeOperatingSystem { HasAdminRights = true };

		var run = await CommandRun.Start(["--data-dir", DataDirectory], Clock,
			services => services.Replace(ServiceDescriptor.Singleton<IOperatingSystem>(system)));

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("admin rights", run.Error);
		Assert.False(Directory.Exists(DataDirectory));
	}
}
