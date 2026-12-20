/// <summary>A prefix is never silently repurposed while a channel is unavailable.</summary>
public sealed class SBChatChannel
{
	public SBInstance Module;
	public string Name;
	public string Permission;
	public string Prefix;
	public string Color;

	public bool Allows( SuperuserHostState state, string id ) => id is not null && !Module.Failed &&
		(Permission == "" || (state.IsPermission( Permission ) && state.Has( id, Permission )));
}
