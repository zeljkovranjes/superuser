/// <summary>
/// The bar above the sections while the menu shows another server: which one, its state, how old that is, and the way back. A
/// second strip says when nothing can be changed there and why.
/// </summary>
public sealed class SUNetBanner : Sandbox.UI.Panel
{
	SuperuserMenuRoot _root;
	Sandbox.UI.Label _name;
	Sandbox.UI.Label _meta;
	Sandbox.UI.Label _age;
	Sandbox.UI.Panel _strip;
	Sandbox.UI.Label _why;
	float _next;

	public SUNetBanner( SuperuserMenuRoot root )
	{
		_root = root;
		AddClass( "net-remote" );
		var bar = AddChild<Sandbox.UI.Panel>( "net-remote-bar ui-compact-actions" );
		SuperuserIcons.Add( bar, "globe" );
		SUNetWords.Text( bar, "REMOTE CONTROL", "net-remote-badge" );
		_name = SuperuserText.Clip( bar.AddChild( new Sandbox.UI.Label( root.Data.Remote.Name, "net-remote-name" ) ) );
		_meta = SuperuserText.Clip( bar.AddChild( new Sandbox.UI.Label( "", "net-remote-meta" ) ) );
		_age = bar.AddChild( new Sandbox.UI.Label( "", "net-remote-age" ) );
		System.Action back = () => { _root.ShowServer( "" ); };
		SUNetWords.Button( bar, "Return to Local Server", "primary net-return", back );
		_strip = AddChild<Sandbox.UI.Panel>( "net-remote-strip hidden" );
		SuperuserIcons.Add( _strip, "warning" );
		_why = _strip.AddChild( new Sandbox.UI.Label( "", "net-remote-why" ) );
		Refresh();
	}

	public override void Tick()
	{
		base.Tick();
		if ( RealTime.Now < _next ) return;
		_next = RealTime.Now + 0.5f;
		Refresh();
	}

	void Refresh()
	{
		var remote = _root.Data.Remote;
		var state = remote.State;
		if ( state is null ) return;
		_name.Text = state.Name;
		var map = state.Map;
		var parts = new List<string>();
		if ( map != "" ) parts.Add( map );
		if ( state.Gamemode != "" ) parts.Add( SUNetWords.Game( state.Gamemode ) );
		if ( state.Live ) parts.Add( state.Players + "/" + state.MaxPlayers + " " + SuperuserLocale.Text( "Players" ) );
		_meta.Text = string.Join( " · ", parts );
		_age.Text = state.SeenTicks > 0 ? SuperuserLocale.Text( "Last Sync" ) + ": " + SUNetWords.Ago( state.SeenTicks ) : "";
		var offline = remote.Offline;
		var why = remote.Refused == "" && remote.Waiting ? "" : remote.ReadOnly();
		_strip.SetClass( "hidden", why == "" );
		_why.Text = why == "" ? "" : offline ? SuperuserLocale.Text( "Server Offline - Read-Only Cache" ) + ". " + SuperuserLocale.Text( "Actions are back once it checks in again." ) : why;
	}
}
