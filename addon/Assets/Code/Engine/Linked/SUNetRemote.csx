public sealed class SUNetRemote
{
	public string Looking( SuperuserHostState state ) => "-";
	public void Unlinked( SuperuserHostState state, SuperuserHost host ) { }
	public bool MayView( SuperuserHostState state, string id ) => false;
	public void Describe( SuperuserHostState state, string id, JsonObject json ) { }
	public SuperuserCommandResult ChangeStaff( SuperuserHostState state, SuperuserHost host, string actor, SUNetStaff staff ) => null;
}
