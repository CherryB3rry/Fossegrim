using System.Collections.Immutable;
using Fossegrim.Media.Tools;

namespace Fossegrim.Media.Tests;

/// <summary>A search path with the programs the test puts on it, in <c>/usr/bin</c>.</summary>
internal sealed class FakeSearchPath : ISearchPath
{
	private ImmutableHashSet<string> programs = [];

	public string Add(string program)
	{
		ImmutableInterlocked.Update(ref programs, all => all.Add(program));
		return PathOf(program);
	}

	public static string PathOf(string program) => $"/usr/bin/{program}";

	public string? Find(string program) => programs.Contains(program) ? PathOf(program) : null;
}
