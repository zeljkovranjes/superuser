/// <summary>The server switcher in the menu's title bar: this server and every linked one this person may look at, with their player counts.</summary>
public sealed class SUNetSwitcher : Sandbox.UI.Panel
{
	SuperuserMenuRoot _root;
	SuperuserDropdown _pick;
	string _shown = "";

	public SUNetSwitcher( SuperuserMenuRoot root )
	{
		_root = root;
		AddClass( "net-switcher hidden" );
		_pick = AddChild( new SuperuserDropdown() );
		_pick.Badge( "globe", "" );
		System.Action<string> pick = id => { Pick( id ); };
		_pick.Changed = pick;
	}

	void Pick( string id )
	{
		var current = _root.Data.Remote is null ? "" : _root.Data.Remote.Server;
		if ( id != current ) _root.ShowServer( id );
	}

	public override void Tick()
	{
		base.Tick();
		var network = _root.Data.Network;
		var others = network.IsLinked && network.MayView ? network.Others() : null;
		var any = others is not null && others.Count > 0;
		SetClass( "hidden", !any );
		if ( !any || !_root.IsOpen ) return;
		if ( _shown == "" || HasHovered || _pick.HasClass( "open" ) ) SUNetAsk.List( this );
		var current = _root.Data.Remote is null ? "" : _root.Data.Remote.Server;
		var text = current;
		foreach ( var server in others ) text += "|" + server.Id + server.Name + server.Count() + server.WhyNotView();
		if ( text == _shown || _pick.HasClass( "open" ) ) return;
		_shown = text;
		_pick.ClearChoices();
		_pick.Add( "", SuperuserLocale.Text( "This Server (Local)" ) );
		// Filled or empty: the dot also reads without its colour
		foreach ( var server in others ) _pick.AddWithHint( server.Id, (server.Live && server.Online ? "● " : "○ ") + server.Name, server.WhyNotView() == "" ? server.Count() : server.WhyNotView() );
		_pick.Set( current, false );
	}
}
