using System.Net.Sockets;
using Fossegrim.Core;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Devices;
using Fossegrim.Core.Media;
using Fossegrim.Media;
using Fossegrim.Media.Processes;
using Fossegrim.Media.Tools;
using Fossegrim.Core.Settings;
using Fossegrim.Server.Api;
using Fossegrim.Server.Authentication;
using Fossegrim.Server.Chat;
using Fossegrim.Server.Configuration;
using Fossegrim.Server.Events;
using Fossegrim.Server.Installation;
using Fossegrim.Server.Logging;
using Fossegrim.Server.Networking;
using Fossegrim.Server.Pairing;
using Fossegrim.Server.Storage;
using Fossegrim.TeamSpeak;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Fossegrim.Server;

/// <summary>Composition root: the one place where all parts are created and wired together.</summary>
internal static partial class ServerProgram
{
	/// <param name="replaceServices">Lets tests replace what is outside of the server.</param>
	public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error,
		Action<IServiceCollection>? replaceServices = null)
	{
		if (!CommandLine.TryParse(args, out var commandLine, out var problem))
		{
			await error.WriteLineAsync(problem);
			await error.WriteLineAsync(CommandLine.Usage);
			return 2;
		}

		try
		{
			switch (commandLine.Command)
			{
			case ServerCommand.Help:
				await output.WriteLineAsync(CommandLine.Usage);
				return 0;

			case ServerCommand.Pair:
				await using (var app = CreateApp(commandLine.ConfigurationArguments, output, replaceServices))
				{
					app.Services.GetRequiredService<PairCommand>().Run(commandLine.PairRole);
				}
				return 0;

			case ServerCommand.InstallService:
				await using (var app = CreateApp(commandLine.ConfigurationArguments, output, replaceServices))
				{
					await app.Services.GetRequiredService<ServiceInstaller>().Install();
				}
				return 0;

			default:
				await using (var app = CreateApp(commandLine.ConfigurationArguments, output, replaceServices))
				{
					if (app.Services.GetRequiredService<IOperatingSystem>().HasAdminRights)
						throw new CommandException(
							"Fossegrim does not run with admin rights. Start it as a normal user, or install it as a service with install-service.");
					Prepare(app);
					await Run(app);
				}
				return 0;
			}
		}
		catch (Exception e) when (e is CommandException or IOException or UnauthorizedAccessException or SqliteException)
		{
			await error.WriteLineAsync(e.Message);
			return 1;
		}
	}

	/// <summary>Has to run before the server is started.</summary>
	public static void Prepare(WebApplication app)
	{
		app.Services.GetRequiredService<DataDirectory>().Create();
		app.Services.GetRequiredService<Database>().Migrate();
		app.Services.GetRequiredService<ServerSettingsService>().Start();
		app.Services.GetRequiredService<LogFileProvider>().Start();
		app.Services.GetRequiredService<TeamSpeakLogging>().Start();
		var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Fossegrim.Server");
		LogStart(logger, ServerVersion.Text, app.Services.GetRequiredService<DataDirectory>().Path);
		app.Services.GetRequiredService<ServerCertificate>().CreateIfMissing();
		Listen(app);
	}

	private static async Task Run(WebApplication app)
	{
		var address = app.Services.GetRequiredService<ListenAddress>().EndPoint;
		try
		{
			await app.RunAsync();
		}
		catch (SocketException e)
		{
			throw new CommandException($"Cannot listen on {address}: {e.Message}");
		}
	}

	public static WebApplication CreateApp(string[] configurationArguments, TextWriter output,
		Action<IServiceCollection>? replaceServices = null)
	{
		var builder = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			Args = configurationArguments,
			// Read appsettings.json from next to the program, not from wherever it was started.
			ContentRootPath = AppContext.BaseDirectory,
		});
		AddLogging(builder);
		// Both do nothing unless the service manager has started the server.
		builder.Services.AddSystemd();
		builder.Services.AddWindowsService(service => service.ServiceName = WindowsServiceManager.ServiceName);
		var options = ServerOptions.Read(builder.Configuration);
		ListenOnlyWhereTold(builder.WebHost);

		var services = builder.Services;
		services.AddSingleton(TimeProvider.System);
		services.AddSingleton(new ConsoleOutput(output));
		services.AddSingleton(options);
		AddCore(services);
		AddStorage(services);
		AddTeamSpeak(services);
		AddMedia(services);
		AddApi(services);
		services.AddSingleton<ListenAddress>();
		services.AddSingleton<ServerCertificate>();
		services.AddSingleton<IMachineAddress, MachineAddress>();
		services.AddSingleton<IBotErrorReport, BotErrorLog>();
		services.AddHostedService<BotHost>();
		services.AddSingleton<IChatTexts, ChatTexts>();
		services.AddHostedService<ChatCommands>();
		services.AddHostedService<PairingAnnouncement>();
		services.AddSingleton<PairCommand>();
		services.AddSingleton<IOperatingSystem, HostOperatingSystem>();
		services.AddSingleton<ServiceInstaller>();
		replaceServices?.Invoke(services);

		var app = builder.Build();
		app.UseRequestLogging();
		UseProblemDetails(app);
		app.UseAuthentication();
		app.UseAuthorization();

		var api = app.MapGroup("/api/v1");
		api.MapStatus();
		api.MapPairing();
		api.MapServerSettings();
		api.MapDevices();
		api.MapBots();
		api.MapShutdown();
		app.MapHub<EventHub>(EventHub.Path);
		return app;
	}

	/// <summary>
	/// Console and files, with the level of the server settings. The rules of .NET's configuration do not count, so that
	/// nothing can turn on the logs that would show parts of requests.
	/// </summary>
	private static void AddLogging(WebApplicationBuilder builder)
	{
		var level = new LogLevelFilter();
		builder.Logging.ClearProviders();
		builder.Logging.AddConsole();
		builder.Services.AddSingleton<LogFileProvider>();
		builder.Services.AddSingleton<ILoggerProvider>(services => services.GetRequiredService<LogFileProvider>());
		builder.Services.AddSingleton<ILogLevelSwitch>(level);
		builder.Services.PostConfigure<LoggerFilterOptions>(options =>
		{
			options.Rules.Clear();
			options.MinLevel = LogLevel.Trace;
			options.Rules.Add(new LoggerFilterRule(null, null, null, level.IsEnabled));
		});
	}

	/// <summary>No other way to configure addresses in ASP.NET Core may open the server to the network.</summary>
	private static void ListenOnlyWhereTold(ConfigureWebHostBuilder webHost)
	{
		webHost.PreferHostingUrls(false);
		// Replaces the endpoints from the "Kestrel" section of the configuration.
		webHost.ConfigureKestrel(kestrel => kestrel.Configure());
	}

	/// <summary>Plain HTTP never leaves the machine: every address that others can reach is HTTPS only.</summary>
	private static void Listen(WebApplication app)
	{
		var address = app.Services.GetRequiredService<ListenAddress>();
		app.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value.Listen(address.EndPoint, endpoint =>
		{
			if (!address.IsNetworkAccess)
				return;
			// No HTTP/3, which would also need the port for UDP.
			endpoint.Protocols = HttpProtocols.Http1AndHttp2;
			endpoint.UseHttps(app.Services.GetRequiredService<ServerCertificate>().Certificate);
		});
	}

	/// <summary>
	/// Every error without a body gets Problem Details. ASP.NET Core's defaults would answer in plain text
	/// to a client that does not ask for JSON.
	/// </summary>
	private static void UseProblemDetails(WebApplication app)
	{
		app.UseExceptionHandler(new ExceptionHandlerOptions { ExceptionHandler = WriteProblem });
		app.UseStatusCodePages(context => WriteProblem(context.HttpContext));

		static Task WriteProblem(HttpContext context) =>
			TypedResults.Problem(statusCode: context.Response.StatusCode).ExecuteAsync(context);
	}

	private static void AddCore(IServiceCollection services)
	{
		services.AddSingleton<PairingService>();
		services.AddSingleton<PairedDevices>();
		services.AddSingleton<DeviceService>();
		services.AddSingleton<ServerSettingsService>();
		services.AddSingleton<MediaSources>();
		services.AddSingleton<BotManager>();
		services.AddSingleton<BotService>();
		services.AddSingleton<ServerShutdown>();
	}

	private static void AddStorage(IServiceCollection services)
	{
		services.AddSingleton<DataDirectory>();
		services.AddSingleton<Database>();
		services.AddSingleton<IDeviceStore, SqliteDeviceStore>();
		services.AddSingleton<IServerSettingsStore, SqliteServerSettingsStore>();
		services.AddSingleton<ServerAddressStore>();
		services.AddSingleton<SecretFiles>();
		services.AddSingleton<IBotStore, SqliteBotStore>();
		services.AddSingleton<IBotSecretStore, FileBotSecretStore>();
	}

	private static void AddTeamSpeak(IServiceCollection services)
	{
		services.AddSingleton<IVoiceConnectionFactory, TeamSpeakConnectionFactory>();
		services.AddSingleton<IVoiceIdentities, TeamSpeakIdentities>();
		services.AddSingleton<TeamSpeakLogging>();
	}

	private static void AddMedia(IServiceCollection services)
	{
		services.AddSingleton<IProcessRunner, ProcessRunner>();
		services.AddSingleton(new MediaTools());
		services.AddSingleton<ISearchPath, SystemSearchPath>();
		services.AddSingleton(provider => new GitHubReleases(new SocketsHttpHandler(), provider.GetRequiredService<TimeProvider>()));
		services.AddSingleton(provider => ManagedYtDlp.OnThisMachine(provider.GetRequiredService<DataDirectory>().ToolsDirectory));
		services.AddSingleton<ToolManager>();
		services.AddSingleton<IMediaToolSwitch>(provider => provider.GetRequiredService<ToolManager>());
		services.AddHostedService<ToolChecks>();
		services.AddSingleton<IMediaSource, YoutubeSource>();
		services.AddSingleton<IAudioSourceFactory, FfmpegAudioSourceFactory>();
	}

	private static void AddApi(IServiceCollection services)
	{
		// Same answer to a malformed request in every environment.
		services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

		services
			.AddAuthentication(DeviceTokenHandler.SchemeName)
			.AddScheme<AuthenticationSchemeOptions, DeviceTokenHandler>(DeviceTokenHandler.SchemeName, null);
		// Every request needs a device token unless its endpoint explicitly allows anonymous access.
		// This also covers paths that do not exist.
		services.AddAuthorizationBuilder().SetFallbackPolicy(
			new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
		services.AddSignalR();
		services.AddSingleton<EventConnections>();
		services.AddSingleton<IBotEventSink>(provider => provider.GetRequiredService<EventConnections>());
		services.AddSingleton<IDeviceEventSink>(provider => provider.GetRequiredService<EventConnections>());
	}

	[LoggerMessage(LogLevel.Information, "Fossegrim {Version} starts with its data in {DataDirectory}")]
	private static partial void LogStart(ILogger logger, string version, string dataDirectory);
}
