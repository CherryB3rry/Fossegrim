using CommunityToolkit.Mvvm.ComponentModel;
using Fossegrim.App.Texts;
using Fossegrim.Contracts;

namespace Fossegrim.App.Setup;

/// <summary>One program of the server as the server last told, with how to get it when it is missing.</summary>
internal sealed partial class ToolViewModel(string name, Func<ToolState, string?> hint) : ObservableObject
{
	public string Name { get; } = name;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(StateText), nameof(Hint), nameof(IsFine))]
	public partial ToolState State { get; private set; } = ToolState.Checking;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(StateText))]
	public partial string? Version { get; private set; }

	public string StateText => State switch
	{
		ToolState.Checking => AppTexts.ToolChecking,
		ToolState.Found when Version is not null => string.Format(AppTexts.Culture, AppTexts.ToolFoundVersion, Version),
		ToolState.Found => AppTexts.ToolFound,
		ToolState.Missing => AppTexts.ToolMissing,
		_ => string.Format(AppTexts.Culture, AppTexts.ToolTooOld, Version),
	};

	/// <summary>What to do about the program; <c>null</c> when nothing needs doing.</summary>
	public string? Hint => hint(State);

	public bool IsFine => State == ToolState.Found;

	public void Apply(ToolStatus status)
	{
		State = status.State;
		Version = status.Version;
	}

	public override string ToString() => $"{Name}: {State} {Version}";
}
