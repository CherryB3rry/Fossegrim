using System.Net;
using Microsoft.Data.Sqlite;

namespace Fossegrim.Server.Tests;

public sealed class FirstStartTests : ServerTest
{
	[Fact]
	public void CreatesDatabaseAndSecretsFolder()
	{
		StartServer();

		Assert.True(File.Exists(Path.Combine(DataDirectory, "fossegrim.db")));
		Assert.True(Directory.Exists(Path.Combine(DataDirectory, "secrets")));
	}

	[Fact]
	public void PrintsPairingLink()
	{
		var server = StartServer();

		Assert.Matches(@"fossegrim://127\.0\.0\.1:5443/pair\?code=[2-9A-HJKMNP-Z]{4}-[2-9A-HJKMNP-Z]{4}\s", server.Output);
	}

	[Fact]
	public async Task DevicesSurviveARestartAndNoNewLinkIsPrinted()
	{
		var first = StartServer();
		var pairing = await first.Pair(first.PrintedCode());
		first.Dispose();

		var second = StartServer();

		Assert.True(await second.Accepts(pairing.Token));
		Assert.DoesNotContain("fossegrim://", second.Output);
	}

	[Fact]
	public async Task CodeOfThePairCommandSurvivesARestart()
	{
		var first = StartServer();
		await first.Pair(first.PrintedCode());
		var code = await PairCommandCode();
		first.Dispose();

		using var response = await StartServer().PostPairing(code);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	public async Task RestartBeforePairingReplacesTheLink()
	{
		var first = StartServer();
		var oldCode = first.PrintedCode();
		first.Dispose();
		var second = StartServer();

		using var old = await second.PostPairing(oldCode);
		Assert.Equal(HttpStatusCode.Forbidden, old.StatusCode);
		await second.Pair(second.PrintedCode());
	}

	[Fact]
	public void EmptyDatabaseIsMigrated()
	{
		Directory.CreateDirectory(DataDirectory);
		File.Create(DatabaseFile).Dispose();

		Assert.NotEmpty(StartServer().PrintedCode());
		Assert.NotEqual(0L, SchemaVersion);
	}

	[Fact]
	public async Task DatabaseOfANewerVersionIsRefused()
	{
		StartServer().Dispose();
		SchemaVersion = 1000;

		var server = await CommandRun.Start(["--data-dir", DataDirectory], Clock);
		var pair = await CommandRun.Start(["pair", "--data-dir", DataDirectory], Clock);

		Assert.Equal(1, server.ExitCode);
		Assert.Equal(1, pair.ExitCode);
		Assert.Contains("newer version", server.Error);
		Assert.Equal(1000L, SchemaVersion);
	}

	[Fact]
	public async Task OnlyHashesOfTokenAndCodeAreStored()
	{
		var server = StartServer();
		var pairing = await server.Pair(server.PrintedCode());
		var openCode = await PairCommandCode();

		foreach (var file in Directory.EnumerateFiles(DataDirectory, "*", SearchOption.AllDirectories))
		{
			var content = await File.ReadAllTextAsync(file, System.Text.Encoding.Latin1, TestContext.Current.CancellationToken);
			Assert.DoesNotContain(pairing.Token, content);
			Assert.DoesNotContain(openCode, content);
			Assert.DoesNotContain(openCode.Replace("-", ""), content);
		}
	}

	[Fact]
	public void OnlyTheServerUserCanReadTheData()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Unix file modes");
			return;
		}
		StartServer();

		AssertPrivate(new DirectoryInfo(DataDirectory));
		AssertPrivate(new DirectoryInfo(SecretsDirectory));
		AssertPrivate(new FileInfo(DatabaseFile));
	}

	[Fact]
	public void LoosePermissionsAreTightenedOnStart()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Unix file modes");
			return;
		}
		const UnixFileMode everyone = (UnixFileMode)0b111_111_111;
		Directory.CreateDirectory(SecretsDirectory);
		File.SetUnixFileMode(SecretsDirectory, everyone);
		File.Create(DatabaseFile).Dispose();
		File.SetUnixFileMode(DatabaseFile, everyone);

		StartServer();

		AssertPrivate(new DirectoryInfo(SecretsDirectory));
		AssertPrivate(new FileInfo(DatabaseFile));
	}

	private string DatabaseFile => Path.Combine(DataDirectory, "fossegrim.db");

	private string SecretsDirectory => Path.Combine(DataDirectory, "secrets");

	private long SchemaVersion
	{
		get => (long)Sql("PRAGMA user_version")!;
		set => Sql($"PRAGMA user_version = {value}");
	}

	private object? Sql(string sql)
	{
		using var connection = new SqliteConnection($"Data Source={DatabaseFile};Pooling=False");
		connection.Open();
		using var command = connection.CreateCommand();
		command.CommandText = sql;
		return command.ExecuteScalar();
	}

	private static void AssertPrivate(FileSystemInfo entry)
	{
		const UnixFileMode othersAndGroup = (UnixFileMode)0b000_111_111;
		Assert.Equal((UnixFileMode)0, entry.UnixFileMode & othersAndGroup);
	}
}
