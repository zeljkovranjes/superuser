/// <summary>Where a new ban, gag or warning counts, in every form that makes one: the whole network, or only the server shown.</summary>
public static class SUNetScopeToggle
{
	/// <summary>Null when there is no network, or the action isn't shared.</summary>
	public static SuperuserSegmented Add( Sandbox.UI.Panel form, SuperuserMenuData data, string action )
	{
		var network = data.Network;
		if ( !network.IsLinked || network.State == SUNetSync.Revoked || action != "ban" && action != "banip" && action != "gag" && action != "warn" ) return null;
		form.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Scope" ), "player-modal-label" ) );
		var scope = form.AddChild( new SuperuserSegmented() );
		scope.AddClass( "player-length net-scope" );
		var everywhere = scope.Add( "all", SuperuserLocale.Text( "Whole Network" ), "globe", SuperuserLocale.Text( "Counts on every linked server" ) );
		scope.Add( "here", data.Remote is null ? SuperuserLocale.Text( "This Server Only" ) : data.Remote.Name, "", "" );
		var why = network.WhyNotEverywhere;
		scope.Set( why == "" ? "all" : "here", false );
		if ( why == "" ) return scope;
		if ( everywhere is SuperuserButton button ) button.SetEnabled( false, SuperuserLocale.Text( why ) );
		System.Action<string> only = value => { if ( value != "here" ) scope.Set( "here", false ); };
		scope.Changed = only;
		form.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( why ), "player-modal-note" ) );
		return scope;
	}
}
