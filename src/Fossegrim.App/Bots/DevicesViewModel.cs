using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Connection;
using Fossegrim.App.Texts;
using Fossegrim.Contracts;

namespace Fossegrim.App.Bots;

/// <summary>
/// The devices paired with the server, for an Owner to rename, promote and revoke, and pairing codes for new ones.
/// Follows the changes other Owners make. Lives on the UI thread.
/// </summary>
internal sealed partial class DevicesViewModel(ServerApi api, Guid thisDevice, Func<Task> close, CancellationToken stop)
	: ObservableObject
{
	private long version;

	public ObservableCollection<DeviceViewModel> Devices { get; } = [];

	[ObservableProperty]
	public partial bool IsLoaded { get; private set; }

	/// <summary>The last pairing code created on this page; <c>null</c> before one is created.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(CodeText))]
	public partial PairingCodeResponse? Code { get; private set; }

	/// <summary>How to use <see cref="Code"/>.</summary>
	public string? CodeText => Code is { } code
		? string.Format(AppTexts.Culture, AppTexts.PairingCodeShown, code.Code,
			code.ExpiresAt.ToLocalTime().ToString("t", AppTexts.Culture))
		: null;

	[ObservableProperty]
	public partial string? Problem { get; private set; }

	/// <summary>Loads the list, also to show when each device was last seen, which no event tells.</summary>
	[RelayCommand]
	public Task LoadAsync() => Guarded(async () =>
	{
		var list = await api.Devices(stop);
		// Loaded on purpose: also after a restart of the server, whose versions start again.
		version = 0;
		Apply(list.Version, list.Devices);
		IsLoaded = true;
	});

	/// <summary>Shows the list as the server sent it, unless a newer one is shown already.</summary>
	public void Apply(long listVersion, IReadOnlyList<PairedDevice> devices)
	{
		if (listVersion < version)
			return;
		version = listVersion;
		foreach (var gone in Devices.Where(shown => devices.All(device => device.Id != shown.Id)).ToList())
			Devices.Remove(gone);
		for (var i = 0; i < devices.Count; i++)
		{
			var shown = Devices.FirstOrDefault(device => device.Id == devices[i].Id);
			if (shown is null)
				Devices.Insert(Math.Min(i, Devices.Count), new DeviceViewModel(devices[i], devices[i].Id == thisDevice));
			else
				shown.Apply(devices[i]);
		}
	}

	[RelayCommand]
	private Task Close() => close();

	[RelayCommand]
	private Task Rename(DeviceViewModel device) => Guarded(async () =>
		device.Apply(await api.ChangeDevice(device.Id, new ChangeDeviceRequest(device.Name.Trim(), null), stop)));

	/// <summary>An Owner stays one: there is no way back to Operator.</summary>
	[RelayCommand]
	private Task Promote(DeviceViewModel device) => Guarded(async () =>
		device.Apply(await api.ChangeDevice(device.Id, new ChangeDeviceRequest(null, DeviceRole.Owner), stop)));

	/// <summary>Never this device: one click would lock the user out of the server.</summary>
	[RelayCommand]
	private Task Revoke(DeviceViewModel device) => device.CanRevoke
		? Guarded(async () =>
		{
			await api.RevokeDevice(device.Id, stop);
			Devices.Remove(device);
		})
		: Task.CompletedTask;

	[RelayCommand]
	private Task CreateCode(DeviceRole role) => Guarded(async () => Code = await api.CreatePairingCode(role, stop));

	private Task Guarded(Func<Task> work)
	{
		Problem = null;
		return UserAction.Request(work, problem => Problem = problem, stop);
	}
}

/// <summary>A paired device. Its name can be edited and then saved with <see cref="DevicesViewModel.RenameCommand"/>.</summary>
internal sealed partial class DeviceViewModel : ObservableObject
{
	public DeviceViewModel(PairedDevice device, bool isThisDevice)
	{
		Id = device.Id;
		IsThisDevice = isThisDevice;
		Apply(device);
	}

	public Guid Id { get; }

	/// <summary>Whether it is the device the app runs on.</summary>
	public bool IsThisDevice { get; }

	/// <summary>Whether it may be revoked from here: every device but this one.</summary>
	public bool CanRevoke => !IsThisDevice;

	[ObservableProperty]
	public partial string Name { get; set; } = "";

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(RoleText), nameof(CanPromote))]
	public partial DeviceRole Role { get; private set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(LastSeenText))]
	public partial DateTimeOffset LastSeen { get; private set; }

	public string RoleText => Role == DeviceRole.Owner ? AppTexts.DeviceRoleOwner : AppTexts.DeviceRoleOperator;

	public string LastSeenText =>
		string.Format(AppTexts.Culture, AppTexts.DeviceLastSeen, LastSeen.ToLocalTime().ToString("g", AppTexts.Culture));

	public bool CanPromote => Role == DeviceRole.Operator;

	public void Apply(PairedDevice device)
	{
		Name = device.Name;
		Role = device.Role;
		LastSeen = device.LastSeen;
	}
}
