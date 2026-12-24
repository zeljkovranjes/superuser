/// <summary>
/// The Server page, for the server the menu shows: its state, the map, a restart, an announcement and its modules' state. On
/// the server this player is on it works without any network. On another one every risky action is confirmed on the page.
/// </summary>
public sealed class SUServerSection : SuperuserMenuSection
{
	Sandbox.UI.Panel _body;
	SuperuserMenuData _data;
	Dictionary<string, Sandbox.UI.Label> _metrics = new Dictionary<string, Sandbox.UI.Label>();
	SuperuserTextField _announce;
	SuperuserButton _send;
	SuperuserDropdown _maps;
	SuperuserTextField _map;
	SuperuserButton _change;
	Sandbox.UI.Label _mapWhy;
	Sandbox.UI.Label _mapNote;
	int _asked;
	SuperuserSegmented _delay;
	SuperuserButton _restart;
	Sandbox.UI.Label _restartWhy;
	bool _offered;
	SuperuserMenuQuery _query = SuperuserRanksRules.Query( "maps", "", "", 0 );
	int _version = -1;
	float _next;

	public override string Id() => "server";
	public override string Title() => SuperuserLocale.Text( "Server" );
	public override string Icon() => "wireless";
	public override int Order() => 42;
	public override string Permission() => SuperuserPermissions.ScriptMap + "|" + SuperuserPermissions.ServerAnnounce + "|" + SuperuserPermissions.ServerRestart;
	public override float PopWidth() => 720f;
	public override float PopHeight() => 520f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.StyleSheet.Load( "/Code/UI/Network/SUNet.scss" );
		body.AddClass( "superuser-scroll" );
		var strip = body.AddChild<Sandbox.UI.Panel>( "net-metrics" );
		foreach ( var name in new string[] { "Players", "Gamemode", "Map", "Tickrate / Frame", "Uptime" } )
		{
			var cell = strip.AddChild<Sandbox.UI.Panel>( "net-metric" );
			SUNetWords.Text( cell, name, "net-metric-name" );
			_metrics[name] = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "…", "net-metric-value" ) ) );
		}
		var say = Group( "Broadcast Announcement", "Everyone on the server reads it in chat." );
		var line = say.AddChild<Sandbox.UI.Panel>( "net-actions" );
		_announce = SuperuserSearchInput.Plain( line, SuperuserLocale.Text( "What to say" ), "", 256 );
		System.Action send = Announce;
		_send = SUNetWords.Button( line, "Send", "primary", send );
		System.Func<string, bool> keys = key => { if ( key != "enter" && key != "pad_enter" ) return false; Announce(); return true; };
		_announce.Keys = keys;

		var maps = Group( "Change Map", "Everyone stays connected and loads the new map after a 10 second countdown." );
		var choose = maps.AddChild<Sandbox.UI.Panel>( "net-actions" );
		_maps = choose.AddChild( new SuperuserDropdown() );
		Hint( "Pick a map" );
		_maps.SearchById = true;
		System.Action<string> picked = map => { _map.Text = map; };
		_maps.Changed = picked;
		_map = SuperuserSearchInput.Plain( choose, "facepunch.flatgrass", SuperuserLocale.Text( "Any published map, as org.map" ), 65 );
		System.Action change = ChangeMap;
		_change = SUNetWords.Button( choose, "Change Map", "destructive", change );
		_mapWhy = SUNetWords.Text( maps, "", "net-hint hidden" );
		_mapNote = SUNetWords.Text( maps, "", "net-hint hidden" );

		var restart = Group( "Restart Server", "Players are disconnected. The server stays off unless its host starts it again." );
		var when = restart.AddChild<Sandbox.UI.Panel>( "net-actions" );
		_delay = when.AddChild( new SuperuserSegmented() );
		_delay.Add( "0", SuperuserLocale.Text( "Now" ), "", "" );
		_delay.Add( "10", "10s", "", "" );
		_delay.Add( "30", "30s", "", "" );
		_delay.Set( "10", false );
		System.Action close = Restart;
		_restart = SUNetWords.Button( when, "Restart Server", "destructive", close );
		_restartWhy = SUNetWords.Text( restart, "", "net-hint hidden" );
	}

	Sandbox.UI.Panel Group( string title, string about )
	{
		SuperuserSectionHeader.Add( _body, SuperuserLocale.Text( title ) );
		var group = _body.AddChild<Sandbox.UI.Panel>( "net-group" );
		SUNetWords.Text( group, about, "net-hint" );
		return group;
	}

	public override void Shown()
	{
		_data = SuperuserMenuSections.Data( _body );
		_version = -1;
	}

	public override void Update()
	{
		if ( _data is null || _version == _data.Version() && RealTime.Now < _next ) return;
		_version = _data.Version();
		_next = RealTime.Now + 1f;
		var server = _data.Server();
		_metrics["Players"].Text = server.Players + "/" + server.MaxPlayers;
		_metrics["Gamemode"].Text = SUNetWords.Game( server.Gamemode );
		_metrics["Map"].Text = server.Map;
		_metrics["Tickrate / Frame"].Text = server.Tickrate.ToString( "0" ) + " / " + server.FrameMs.ToString( "0.0" ) + " ms";
		_metrics["Uptime"].Text = server.StartedTicks <= 0 ? "" : SUNetWords.Length( (DateTime.UtcNow.Ticks - server.StartedTicks) / 10000000L );
		_send.SetEnabled( Why( "announce", SuperuserPermissions.ServerAnnounce, "" ) == "", SuperuserLocale.Text( Why( "announce", SuperuserPermissions.ServerAnnounce, "" ) ) );
		Offer( _change, _mapWhy, Why( "changemap", SuperuserPermissions.ScriptMap, server.MapProblem ) );
		Offer( _restart, _restartWhy, Why( "restartserver", SuperuserPermissions.ServerRestart, server.RestartProblem ) );
		Maps( server.MapProblem == "" && _data.Has( SuperuserPermissions.ScriptMap ) );
	}

	// Asked for while the page is open; the game may still be looking them up
	void Maps( bool wanted )
	{
		if ( !wanted || _offered ) return;
		var page = _data.Page( _query );
		if ( page.State != "ok" || page.Items.Count == 0 || page.Items[0] is not JsonObject json || SUNetJson.List( json, "maps" ) is not JsonArray maps ) return;
		if ( maps.Count == 0 )
		{
			if ( RealTime.Now - page.AnsweredAt <= 3f ) return;
			if ( ++_asked < 5 )
			{
				_data.ForgetPages( "maps" );
				return;
			}
			_offered = true;
			Hint( "No list" );
			_mapNote.Text = SuperuserLocale.Text( "This server has no list of maps to offer. Type a map's name instead." );
			_mapNote.RemoveClass( "hidden" );
			return;
		}
		_offered = true;
		for ( var i = 0; i < maps.Count && i < 256; i++ )
			if ( maps[i] is JsonArray row && row.Count == 2 ) _maps.AddWithHint( SUNetJson.TextOf( row[0] ), SUNetJson.TextOf( row[1] ), SUNetJson.TextOf( row[0] ) );
	}

	void Hint( string text )
	{
		_maps.Placeholder = SuperuserLocale.Text( text );
		_maps.Set( "", false );
	}

	// The game first ("this game can't"), then the rank, then what the other server says
	string Why( string command, string permission, string problem )
	{
		if ( problem != "" ) return problem;
		return _data.Has( permission ) ? _data.WhyNot( command ) : "Your rank can't do this on this server.";
	}

	static void Offer( SuperuserButton button, Sandbox.UI.Label line, string why )
	{
		button.SetEnabled( why == "", SuperuserLocale.Text( why ) );
		line.Text = why == "" ? "" : SuperuserLocale.Text( why );
		line.SetClass( "hidden", why == "" );
	}

	// The name in a question is the one the command is for, taken when it is asked
	string Target => _data.Remote is null ? "" : " [" + _data.Remote.Name + "]";

	void Announce()
	{
		var text = (_announce.Text ?? "").Trim();
		if ( text == "" || Why( "announce", SuperuserPermissions.ServerAnnounce, "" ) != "" ) return;
		if ( SuperuserMenuSections.Change( _body, "announce " + SuperuserMenuLines.Clean( text ), "", "" ) != 0 ) _announce.Text = "";
	}

	void ChangeMap()
	{
		var map = (_map.Text ?? "").Trim().ToLowerInvariant();
		_map.SetClass( "invalid", !SBGameMapTarget.Valid( map ) );
		if ( !SBGameMapTarget.Valid( map ) ) return;
		System.Action yes = () => { SuperuserMenuSections.Change( _body, "changemap " + map, "", "" ); };
		SuperuserModal.Confirm( _body, _data.Remote is null ? SuperuserLocale.Text( "Change the map?" ) : "Change the map of" + Target + "?", $"To {map}, in 10 seconds." + Page(), SuperuserLocale.Text( "Change Map" ), yes );
	}

	void Restart()
	{
		var delay = _delay.Value;
		System.Action yes = () => { SuperuserMenuSections.Change( _body, "restartserver " + delay, "", "" ); };
		SuperuserModal.Confirm( _body, _data.Remote is null ? SuperuserLocale.Text( "Restart this server?" ) : "Restart" + Target + "?",
			(delay == "0" ? "It closes now." : $"Players are warned, then it closes in {delay} seconds.") + " It stays off unless its host starts it again." + Page(), SuperuserLocale.Text( "Restart Server" ), yes );
	}

	string Page() => _data.Remote is null ? "" : " You confirm it on the page that opens in the Steam overlay.";
}
