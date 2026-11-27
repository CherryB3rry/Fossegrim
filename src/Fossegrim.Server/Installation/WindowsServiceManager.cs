using System.Text;

namespace Fossegrim.Server.Installation;

/// <summary>
/// Installs the server as a Windows service. It runs as the virtual account of the service, which Windows creates
/// without admin rights and without a password.
/// </summary>
internal sealed class WindowsServiceManager(IOperatingSystem system) : IServiceManager
{
	public const string ServiceName = "Fossegrim";
	private const string Account = $@"NT SERVICE\{ServiceName}";

	public string AdminRightsHint => "install-service needs admin rights once. Run it in a terminal as administrator.";

	public string LogHint => "Its log is in the Event Viewer under Windows Logs > Application.";

	public void Install(ServiceDefinition service, Action whileStopped)
	{
		var exists = system.Run("sc.exe", "query", ServiceName).Succeeded;
		if (exists)
		{
			// Unlike sc.exe, it waits until the service has stopped.
			system.Require("powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
				$"Stop-Service -Name {ServiceName} -ErrorAction Stop");
		}
		whileStopped();

		var commandLine = string.Join(' ', new[] { service.ProgramFile }.Concat(service.Arguments).Select(Quote));
		system.Require("sc.exe", exists ? "config" : "create", ServiceName,
			"binPath=", commandLine,
			"start=", "auto",
			"obj=", Account,
			"DisplayName=", "Fossegrim music bot");
		system.Require("sc.exe", "description", ServiceName, "Music bot for TeamSpeak");
		// Restarts after a crash, like Restart=on-failure of systemd.
		system.Require("sc.exe", "failure", ServiceName, "reset=", "86400", "actions=", "restart/5000/restart/5000/restart/5000");
		system.Require("sc.exe", "start", ServiceName);
	}

	/// <summary>One argument of a Windows command line, which the program reads back as it was.</summary>
	private static string Quote(string argument)
	{
		if (argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c == '"'))
			return argument;

		var quoted = new StringBuilder("\"");
		var backslashes = 0;
		foreach (var c in argument)
		{
			if (c == '\\')
			{
				backslashes++;
				continue;
			}
			// Backslashes count only before a quote.
			quoted.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes);
			quoted.Append(c);
			backslashes = 0;
		}
		quoted.Append('\\', backslashes * 2);
		return quoted.Append('"').ToString();
	}
}
