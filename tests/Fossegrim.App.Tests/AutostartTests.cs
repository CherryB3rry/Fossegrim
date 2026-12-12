using System.Xml.Linq;
using Fossegrim.App.Desktop;
using Fossegrim.Server.Tests;

namespace Fossegrim.App.Tests;

/// <summary>The autostart of each operating system, written into a directory of the test instead of the real one.</summary>
public sealed class AutostartTests : IDisposable
{
	private static readonly string[] Server = ["/opt/My Apps/fossegrim-server", "--desktop", "--data-dir", "/home/me/50%/fossegrim"];

	private readonly TemporaryDirectory directory = new();
	private readonly RecordingCommands commands = new();

	private string Home => directory.NewPath("home");

	[Fact]
	public void SystemdUserUnitStartsTheServerAtLogin()
	{
		var autostart = new SystemdUserAutostart(Path.Combine(Home, ".config"), Server, commands);

		autostart.TurnOn();

		Assert.True(autostart.IsOn);
		var unit = File.ReadAllText(Path.Combine(Home, ".config", "systemd", "user", "fossegrim.service"));
		Assert.Contains("""ExecStart="/opt/My Apps/fossegrim-server" --desktop --data-dir /home/me/50%%/fossegrim""", unit);
		Assert.Contains("Restart=on-failure", unit);
		Assert.Contains("WantedBy=default.target", unit);
		Assert.Equal(["systemctl --user daemon-reload", "systemctl --user enable fossegrim.service"], commands.Runs);
	}

	[Fact]
	public void SystemdUserUnitIsRemovedAgain()
	{
		var autostart = new SystemdUserAutostart(Path.Combine(Home, ".config"), Server, commands);
		autostart.TurnOn();
		commands.Runs.Clear();

		autostart.TurnOff();

		Assert.False(autostart.IsOn);
		Assert.False(File.Exists(Path.Combine(Home, ".config", "systemd", "user", "fossegrim.service")));
		Assert.Equal(["systemctl --user disable fossegrim.service", "systemctl --user daemon-reload"], commands.Runs);
	}

	[Fact]
	public void SystemdThatRefusesLeavesNoUnit()
	{
		commands.Fails = true;
		var autostart = new SystemdUserAutostart(Path.Combine(Home, ".config"), Server, commands);

		var refused = Assert.Throws<AutostartException>(autostart.TurnOn);

		Assert.Contains("Failed to connect to bus", refused.Message);
		Assert.False(autostart.IsOn);
	}

	[Fact]
	public void LaunchAgentStartsTheServerAtLoginAndAfterACrash()
	{
		string[] server = ["/Applications/Fossegrim & Co.app/Contents/MacOS/server/fossegrim-server", "--desktop"];
		var autostart = new LaunchAgentAutostart(Home, server);

		autostart.TurnOn();

		Assert.True(autostart.IsOn);
		var plist = XDocument.Load(Path.Combine(Home, "Library", "LaunchAgents", "fossegrim.server.plist"));
		var keys = plist.Root!.Element("dict")!.Elements().ToList();
		XElement After(string key) => (XElement)keys.Single(e => e.Name == "key" && e.Value == key).NextNode!;
		Assert.Equal("fossegrim.server", After("Label").Value);
		Assert.Equal(server, After("ProgramArguments").Elements("string").Select(e => e.Value));
		Assert.Equal("true", After("RunAtLoad").Name.LocalName);
		Assert.Equal("false", After("KeepAlive").Elements().Single(e => e.Name == "key" && e.Value == "SuccessfulExit")
			.ElementsAfterSelf().First().Name.LocalName);

		autostart.TurnOff();

		Assert.False(autostart.IsOn);
	}

	[Fact]
	public void WindowsRunsTheAppWhichStartsTheServerWithoutAWindow()
	{
		var key = new FakeRunKey();
		var autostart = new RunKeyAutostart(key, @"C:\Program Files\Fossegrim\fossegrim.exe");

		autostart.TurnOn();

		Assert.True(autostart.IsOn);
		Assert.Equal("\"C:\\Program Files\\Fossegrim\\fossegrim.exe\" --start-server", key.Values["Fossegrim"]);

		autostart.TurnOff();

		Assert.False(autostart.IsOn);
		Assert.Empty(key.Values);
	}

	public void Dispose() => directory.Dispose();

	private sealed class RecordingCommands : ISystemCommands
	{
		public List<string> Runs { get; } = [];

		public bool Fails { get; set; }

		public void Run(string program, params string[] arguments)
		{
			Runs.Add(string.Join(' ', [program, .. arguments]));
			if (Fails)
				throw new AutostartException("Failed to connect to bus: No medium found");
		}
	}

	private sealed class FakeRunKey : IRunKey
	{
		public Dictionary<string, string> Values { get; } = [];

		public string? Get(string name) => Values.GetValueOrDefault(name);

		public void Set(string name, string value) => Values[name] = value;

		public void Remove(string name) => Values.Remove(name);
	}
}
