namespace Fossegrim.Server.Networking;

/// <summary>Finds out under which host other machines probably reach this one.</summary>
internal interface IMachineAddress
{
	string Find();
}
