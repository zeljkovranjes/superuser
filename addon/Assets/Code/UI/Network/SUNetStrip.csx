/// <summary>The strip over the tabs: is it connected, as which server, how often it syncs and what still waits.</summary>
public sealed class SUNetStrip : Sandbox.UI.Panel
{
	SUNetSection _section;
	SuperuserChip _state;
	Sandbox.UI.Label _name;
	Sandbox.UI.Label _why;
	SuperuserChip _mode;
	Sandbox.UI.Label _poll;
	SuperuserChip _waiting;
	SuperuserButton _sync;

	public SUNetStrip( SUNetSection section )
	{
		_section = section;
		AddClass( "net-strip" );
		_state = SuperuserStatusBadge.Add( this, "", "pending" );
		_name = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "net-strip-name" ) ) );
		_why = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "net-strip-why" ) ) );
		_waiting = SuperuserStatusBadge.Add( this, "", "warn" );
		_waiting.Tooltip = SuperuserLocale.Text( "Changes made here that the network hasn't heard of yet. They are kept through a restart." );
		_mode = SuperuserStatusBadge.Add( this, "", "muted" );
		_poll = AddChild( new Sandbox.UI.Label( "", "net-strip-poll" ) );
		_poll.Tooltip = SuperuserLocale.Text( "How often this server asks for news. A change made here is sent at once." );
		System.Action sync = () => { _section.Run( "network sync", "" ); };
		_sync = SUNetWords.Button( this, "Sync Now", "secondary", sync );
	}

	public void Refresh()
	{
		var network = _section.Network;
		if ( network.State == SUNetSync.Revoked ) _state.Set( SuperuserLocale.Text( "Revoked" ), "error" );
		else if ( network.State == SUNetSync.Loading ) _state.Set( SuperuserLocale.Text( "Loading" ), "pending" );
		else if ( network.Online ) _state.Set( SuperuserLocale.Text( "Connected" ), "ok" );
		else _state.Set( SuperuserLocale.Text( "Offline - Using Local Cache" ), "warn" );
		var here = network.Server( network.Here );
		_name.Text = here is null ? "" : here.Name;
		_why.Text = network.State == SUNetSync.Revoked ? SuperuserLocale.Text( "The network owner removed this server." )
			: network.Online ? "" : network.Error + " " + SuperuserLocale.Text( "Known bans and ranks still count. Removals made elsewhere arrive once it is back." );
		_mode.Set( SuperuserLocale.Text( SUNetWords.Mode( network.Mode ) ), "muted" );
		_mode.SetClass( "hidden", !_section.MayManage );
		_poll.Text = SUNetWords.Interval( network.PollMs );
		_waiting.Set( network.Waiting + " " + SuperuserLocale.Text( "queued" ), "warn" );
		_waiting.SetClass( "hidden", network.Waiting == 0 );
		_sync.SetEnabled( network.State != SUNetSync.Revoked && _section.MayManage, "" );
	}
}
