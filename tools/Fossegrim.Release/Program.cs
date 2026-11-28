using Fossegrim.Release;

// Builds the downloads of a release on this machine. It uploads and publishes nothing.
ReleaseOptions options;
try
{
	options = CommandLine.Parse(args, Environment.CurrentDirectory);
}
catch (ArgumentException e)
{
	Console.Error.WriteLine(e.Message);
	Console.Error.WriteLine(CommandLine.Usage);
	return 2;
}

try
{
	foreach (var artifact in Release.Build(options, new DotnetPublisher(options.Repository)))
		Console.WriteLine(artifact);
	return 0;
}
catch (InvalidOperationException e)
{
	Console.Error.WriteLine(e.Message);
	return 1;
}
