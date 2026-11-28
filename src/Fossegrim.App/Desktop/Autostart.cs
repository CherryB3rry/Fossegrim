using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Fossegrim.App.Texts;
using Microsoft.Win32;

namespace Fossegrim.App.Desktop;

/// <summary>The autostart that the operating system of this machine has for its users.</summary>
internal static class Autostart
{
	/// <param name="server">The command line of the server in desktop mode.</param>
	/// <param name="app">The program file of the app, which starts the server without a window on Windows.</param>
	public static IAutostart ForThisMachine(IReadOnlyList<string> server, string app)
	{
		var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		if (OperatingSystem.IsWindows())
			return new RunKeyAutostart(new CurrentUserRunKey(), app);
		if (OperatingSystem.IsMacOS())
			return new LaunchAgentAutostart(home, server);
		var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
		return new SystemdUserAutostart(
			string.IsNullOrEmpty(config) || !Path.IsPathFullyQualified(config) ? Path.Combine(home, ".config") : config,
			server, new ProcessCommands());
	}
}

/// <summary>Commands of the operating system, such as <c>systemctl</c>.</summary>
public interface ISystemCommands
{
	/// <exception cref="AutostartException">It could not be run, or failed.</exception>
	void Run(string program, params string[] arguments);
}

/// <summary>
/// Linux: a systemd unit of the user, which systemd starts when the user logs in. It is enabled, not started, because
/// the server may run already. A crash starts it again; a stop from the app does not.
/// </summary>
/// <param name="configDirectory">The configuration directory of the user, usually <c>~/.config</c>.</param>
public sealed partial class SystemdUserAutostart(string configDirectory, IReadOnlyList<string> server, ISystemCommands commands)
	: IAutostart
{
	public const string Name = "fossegrim.service";

	private string UnitFile => Path.Combine(configDirectory, "systemd", "user", Name);

	public bool IsOn => File.Exists(UnitFile);

	public void TurnOn()
	{
		Directory.CreateDirectory(Path.GetDirectoryName(UnitFile)!);
		File.WriteAllText(UnitFile, Text());
		try
		{
			commands.Run("systemctl", "--user", "daemon-reload");
			commands.Run("systemctl", "--user", "enable", Name);
		}
		catch (AutostartException)
		{
			File.Delete(UnitFile);
			throw;
		}
	}

	public void TurnOff()
	{
		AutostartException? failed = null;
		try
		{
			commands.Run("systemctl", "--user", "disable", Name);
		}
		catch (AutostartException e)
		{
			failed = e;
		}
		File.Delete(UnitFile);
		if (failed is not null)
			throw failed;
		commands.Run("systemctl", "--user", "daemon-reload");
	}

	private string Text()
	{
		var text = new StringBuilder();
		text.AppendLine("# Written by the Fossegrim app for \"Start bot when I log in\". Turning it off there removes this file.");
		text.AppendLine();
		text.AppendLine("[Unit]");
		text.AppendLine("Description=Fossegrim music bot");
		text.AppendLine();
		text.AppendLine("[Service]");
		text.AppendLine($"ExecStart={string.Join(' ', server.Select(Quote))}");
		text.AppendLine("Restart=on-failure");
		text.AppendLine("RestartSec=5");
		text.AppendLine();
		text.AppendLine("[Install]");
		text.AppendLine("WantedBy=default.target");
		return text.ToString();
	}

	/// <summary>One word of a command line in a unit, which systemd reads back as it was.</summary>
	private static string Quote(string word)
	{
		// systemd replaces specifiers like %h and variables like $HOME.
		var escaped = word.Replace("%", "%%", StringComparison.Ordinal).Replace("$", "$$", StringComparison.Ordinal);
		if (PlainWord().IsMatch(word))
			return escaped;
		return $"\"{escaped.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
	}

	[GeneratedRegex(@"^[A-Za-z0-9/._:\-\[\]@+=,%$]+$")]
	private static partial Regex PlainWord();
}

/// <summary>
/// macOS: a LaunchAgent of the user, which launchd loads when the user logs in. It is not loaded now, because the
/// server may run already. A crash starts it again; a stop from the app ends without error and does not.
/// </summary>
/// <param name="home">The home directory of the user.</param>
public sealed class LaunchAgentAutostart(string home, IReadOnlyList<string> server) : IAutostart
{
	public const string Label = "fossegrim.server";

	private string PlistFile => Path.Combine(home, "Library", "LaunchAgents", Label + ".plist");

	public bool IsOn => File.Exists(PlistFile);

	public void TurnOn()
	{
		var plist = new XDocument(
			new XDocumentType("plist", "-//Apple//DTD PLIST 1.0//EN", "http://www.apple.com/DTDs/PropertyList-1.0.dtd", null),
			new XElement("plist", new XAttribute("version", "1.0"),
				new XElement("dict",
					new XElement("key", "Label"), new XElement("string", Label),
					new XElement("key", "ProgramArguments"), new XElement("array", server.Select(word => new XElement("string", word))),
					new XElement("key", "RunAtLoad"), new XElement("true"),
					new XElement("key", "KeepAlive"), new XElement("dict",
						new XElement("key", "SuccessfulExit"), new XElement("false")))));
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(PlistFile)!);
			plist.Save(PlistFile);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			throw new AutostartException(e.Message, e);
		}
	}

	public void TurnOff()
	{
		try
		{
			File.Delete(PlistFile);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			throw new AutostartException(e.Message, e);
		}
	}
}

/// <summary>The values that Windows runs when the user logs in.</summary>
public interface IRunKey
{
	string? Get(string name);

	void Set(string name, string value);

	void Remove(string name);
}

/// <summary>
/// Windows: an entry that runs the app when the user logs in. The app only starts the server, without a window, and
/// ends; the server itself is a console program and would show one.
/// </summary>
/// <param name="app">The program file of the app.</param>
public sealed class RunKeyAutostart(IRunKey key, string app) : IAutostart
{
	public const string Name = "Fossegrim";

	/// <summary>The argument that makes the app start the server and nothing else.</summary>
	public const string StartServerArgument = "--start-server";

	public bool IsOn => key.Get(Name) is not null;

	public void TurnOn() => key.Set(Name, $"\"{app}\" {StartServerArgument}");

	public void TurnOff() => key.Remove(Name);
}

[SupportedOSPlatform("windows")]
internal sealed class CurrentUserRunKey : IRunKey
{
	private const string Path = @"Software\Microsoft\Windows\CurrentVersion\Run";

	public string? Get(string name)
	{
		using var key = Registry.CurrentUser.OpenSubKey(Path);
		return key?.GetValue(name) as string;
	}

	public void Set(string name, string value) => Change(key => key.SetValue(name, value, RegistryValueKind.String));

	public void Remove(string name) => Change(key => key.DeleteValue(name, throwOnMissingValue: false));

	private static void Change(Action<RegistryKey> change)
	{
		try
		{
			using var key = Registry.CurrentUser.CreateSubKey(Path);
			change(key);
		}
		catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
		{
			throw new AutostartException(e.Message, e);
		}
	}
}

/// <summary>Runs a command and waits for it, for a short time.</summary>
internal sealed class ProcessCommands : ISystemCommands
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

	public void Run(string program, params string[] arguments)
	{
		var start = new ProcessStartInfo(program)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
		};
		foreach (var argument in arguments)
			start.ArgumentList.Add(argument);
		try
		{
			using var process = Process.Start(start)!;
			var output = process.StandardOutput.ReadToEndAsync();
			var error = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(Patience))
			{
				process.Kill(entireProcessTree: true);
				throw new AutostartException(string.Format(AppTexts.Culture, AppTexts.AutostartCommandTimedOut, program));
			}
			if (process.ExitCode != 0)
				throw new AutostartException(string.Format(AppTexts.Culture, AppTexts.AutostartCommandFailed,
					string.Join(' ', [program, .. arguments]), (error.Result + output.Result).Trim()));
		}
		catch (System.ComponentModel.Win32Exception e)
		{
			throw new AutostartException(string.Format(AppTexts.Culture, AppTexts.AutostartCommandNotStarted, program, e.Message), e);
		}
	}
}
