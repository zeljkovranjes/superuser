/// <summary>The status line for commands to other servers: "Kick Ralph · Queued", "Executing on X", "Done" or "Failed: why", with the page to open and a way to cancel.</summary>
public sealed class SUNetOrdersBar : Sandbox.UI.Panel
{
	SuperuserMenuRoot _root;
	Dictionary<string, SUNetOrderRow> _rows = new Dictionary<string, SUNetOrderRow>();
	HashSet<string> _hidden = new HashSet<string>();
	int _version = -1;

	public SUNetOrdersBar( SuperuserMenuRoot root )
	{
		_root = root;
		AddClass( "net-orders hidden" );
	}

	public void Dismiss( string id )
	{
		_hidden.Add( id );
		_version = -1;
	}

	public override void Tick()
	{
		base.Tick();
		var data = _root.Local ?? _root.Data;
		if ( _version == data.Version() ) return;
		_version = data.Version();
		var seen = new HashSet<string>();
		foreach ( var order in data.Network.Orders )
		{
			var id = SUNetJson.Text( order, "id" );
			if ( _hidden.Contains( id ) ) continue;
			seen.Add( id );
			if ( !_rows.ContainsKey( id ) ) _rows[id] = AddChild( new SUNetOrderRow( this, id ) );
			_rows[id].Show( order );
		}
		foreach ( var id in _rows.Keys.ToList() )
		{
			if ( seen.Contains( id ) ) continue;
			_rows[id].Delete( false );
			_rows.Remove( id );
		}
		SetClass( "hidden", _rows.Count == 0 );
	}
}

/// <summary>One command.</summary>
public sealed class SUNetOrderRow : Sandbox.UI.Panel
{
	SUNetOrdersBar _bar;
	string _id;
	SuperuserChip _state;
	Sandbox.UI.Label _text;
	Sandbox.UI.Label _message;
	Sandbox.UI.Label _code;
	SuperuserButton _open;
	SuperuserButton _cancel;
	SuperuserIconButton _close;
	string _url = "";
	float _endedAt = -1f;
	bool _kept;

	public SUNetOrderRow( SUNetOrdersBar bar, string id )
	{
		_bar = bar;
		_id = id;
		AddClass( "net-order ui-compact-actions" );
		_state = SuperuserStatusBadge.Add( this, "", "pending" );
		_text = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "net-order-text" ) ) );
		_message = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "net-order-message" ) ) );
		_code = AddChild( new Sandbox.UI.Label( "", "net-order-code" ) );
		System.Action open = () => { SUNetClient.Show( _url ); };
		_open = SUNetWords.Button( this, "Open Page", "secondary", open );
		System.Action cancel = () => { SUNetAsk.Stop( "cancel", _id ); };
		_cancel = SUNetWords.Button( this, "Cancel", "ghost", cancel );
		System.Action close = () => { _bar.Dismiss( _id ); };
		_close = SuperuserIconButton.Close( this, close );
	}

	public void Show( JsonObject order )
	{
		var state = SUNetJson.Text( order, "state" );
		var server = SUNetJson.Text( order, "serverName" );
		var message = SUNetJson.Text( order, "message" );
		_url = SUNetJson.Text( order, "url" );
		_state.Set( SuperuserLocale.Text( SUNetWords.Order( state, server ) ), SUNetWords.OrderTone( state ) );
		_text.Text = SUNetJson.Text( order, "text" ) + "  ·  " + server;
		var ended = state == "succeeded" || state == "failed" || state == "expired" || state == "cancelled";
		_message.Text = ended ? message : "";
		var code = SUNetJson.Text( order, "code" );
		_code.Text = code == "" ? "" : SuperuserLocale.Text( "Code" ) + " " + code;
		_code.SetClass( "hidden", code == "" );
		_open.SetClass( "hidden", _url == "" );
		_cancel.SetClass( "hidden", state != "signin" && state != "waiting" && state != "queued" );
		_close.SetClass( "hidden", !ended );
		_kept = state != "succeeded";
		if ( ended && _endedAt < 0f ) _endedAt = RealTime.Now;
	}

	public override void Tick()
	{
		base.Tick();
		// Done goes by itself; what failed stays until it is read
		if ( _endedAt >= 0f && !_kept && RealTime.Now - _endedAt > 8f ) _bar.Dismiss( _id );
	}
}
