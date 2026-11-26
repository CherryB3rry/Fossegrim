namespace Fossegrim.Server.Installation;

/// <summary>Installs the server as a systemd service of its own user.</summary>
internal sealed class SystemdServiceManager(IOperatingSystem system) : IServiceManager
{
	private const string User = SystemdUnit.User;
	private const string Unit = SystemdUnit.Name;

	public string AdminRightsHint => "install-service needs admin rights once. Run it with sudo.";

	public string LogHint => $"Its log: journalctl -u {Unit}";

	public void Install(ServiceDefinition service, Action whileStopped)
	{
		EnsureUser(service.DataDirectory);
		if (system.Run("systemctl", "is-active", "--quiet", Unit).Succeeded)
			system.Require("systemctl", "stop", Unit);
		whileStopped();

		if (!SystemdUnit.CreatesDataDirectory(service.DataDirectory))
			system.Require("install", "-d", "-m", "700", "-o", User, "-g", User, service.DataDirectory);
		system.WriteFile(SystemdUnit.FilePath, SystemdUnit.Text(service));
		system.Require("systemctl", "daemon-reload");
		system.Require("systemctl", "enable", "--now", Unit);
	}

	/// <summary>A user that may do nothing but run the server. An existing one is used again, unless it is root.</summary>
	private void EnsureUser(string dataDirectory)
	{
		var existing = system.Run("id", "-u", User);
		if (existing.Succeeded)
		{
			if (existing.Output.Trim() == "0")
				throw new CommandException($"The user {User} has admin rights. Fossegrim does not run with admin rights.");
			return;
		}
		system.Require("useradd", "--system", "--user-group", "--no-create-home", "--home-dir", dataDirectory,
			"--shell", "/usr/sbin/nologin", User);
	}
}
