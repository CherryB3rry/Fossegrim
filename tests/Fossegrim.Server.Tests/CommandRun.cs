using Fossegrim.Server.Installation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Fossegrim.Server.Tests;

/// <summary>
/// One run of the server program from its command line, in this process.
/// A server that starts stops again at once.
/// </summary>
internal sealed record CommandRun(int ExitCode, string Output, string Error)
{
	/// <param name="replaceServices">Replaces more of what is outside of the server.</param>
	public static async Task<CommandRun> Start(string[] args, TimeProvider clock,
		Action<IServiceCollection>? replaceServices = null)
	{
		using var output = new StringWriter();
		using var error = new StringWriter();
		var exitCode = await ServerProgram.RunAsync(args, output, error, services =>
		{
			services.Replace(ServiceDescriptor.Singleton(clock));
			new FakeTools().ReplaceIn(services, dataDirectory: null);
			// The machine that runs the tests may have admin rights, as CI on Windows has; the server would refuse to run.
			services.Replace(ServiceDescriptor.Singleton<IOperatingSystem>(new FakeOperatingSystem()));
			services.AddHostedService<StopAtOnce>();
			replaceServices?.Invoke(services);
		});
		return new CommandRun(exitCode, output.ToString(), error.ToString());
	}

	private sealed class StopAtOnce(IHostApplicationLifetime lifetime) : BackgroundService
	{
		protected override Task ExecuteAsync(CancellationToken stoppingToken)
		{
			lifetime.ApplicationStarted.Register(lifetime.StopApplication);
			return Task.CompletedTask;
		}
	}
}
