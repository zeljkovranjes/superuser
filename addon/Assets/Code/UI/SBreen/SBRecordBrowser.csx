/// <summary>Master/detail layout for indexed ranges. The table owns access and command resolution.</summary>
public sealed class SBRecordBrowser : Sandbox.UI.Panel
{
	SBRecordTable _table;
	SBViewWire _node;
	string _subject;
	Sandbox.UI.Panel _list, _inspector, _active;
	List<Sandbox.UI.Label> _ages = new List<Sandbox.UI.Label>();
	List<long> _times = new List<long>();
	Dictionary<string, string> _tones = new Dictionary<string, string>();
	Dictionary<string, string> _icons = new Dictionary<string, string>();
	string _selected = "";

	public SBRecordBrowser( SBRecordTable table, SBViewWire node, string subject )
	{
		_table = table;
		_node = node;
		_subject = subject;
		AddClass( "file-browser hidden" );
		_list = AddChild<Sandbox.UI.Panel>( "file-list superuser-scroll" );
		_list.CanDragScroll = false;
		_inspector = AddChild<Sandbox.UI.Panel>( "file-inspector hidden" );
		Pairs( Option( "tones" ), _tones );
		Pairs( Option( "icons" ), _icons );
	}

	string Option( string key ) => _node.Arg( key, -1, "" );
	static string Read( JsonObject row, string field ) => row[field].GetValue<string>();
	static void Pairs( string text, Dictionary<string, string> map )
	{
		foreach ( var pair in text.Split( ',' ) )
		{
			var parts = pair.Split( ':' );
			if ( parts.Length == 2 ) map[parts[0]] = parts[1];
		}
	}

	static Sandbox.UI.Label Caption( Sandbox.UI.Panel parent, string text, string style )
	{
		var label = SuperuserText.Clip( parent.AddChild( new Sandbox.UI.Label( text, style ) ) );
		label.Tokenize = false;
		return label;
	}

	static string Clock( double seconds )
	{
		var tenths = (long)Math.Round( seconds * 10 );
		return (tenths / 600) + ":" + (tenths / 10 % 60).ToString().PadLeft( 2, '0' ) + "." + (tenths % 10);
	}

	public void AddAction( Sandbox.UI.Panel parent, string local, string label, System.Action run, bool compact )
	{
		var icon = _icons.ContainsKey( local ) ? _icons[local] : "";
		if ( compact )
		{
			if ( icon == "play" ) parent.AddChild( new SuperuserButton( "\uE037", "ghost file-play", run ) ).Tooltip = label;
			else if ( SuperuserIcons.Glyph( icon ) != "" ) parent.AddChild( new SuperuserIconButton( icon, label, "", run ) ).SetClass( "file-delete", icon == "delete" );
			return;
		}
		var style = local == Option( "archive" ) ? "primary" : icon == "delete" ? "destructive" : "secondary";
		var button = parent.AddChild( new SuperuserButton( label, style, run ) );
		if ( icon == "play" ) button.SetChildIndex( button.AddChild( new Sandbox.UI.Label( "\uE037", "file-play-glyph" ) ), 0 );
		else if ( SuperuserIcons.Glyph( icon ) != "" ) button.LeadingIcon( icon );
	}

	void ResetRows()
	{
		_active = null;
		_ages.Clear();
		_times.Clear();
		_list.DeleteChildren( true );
	}

	public void Clear()
	{
		ResetRows();
		Close();
		AddClass( "hidden" );
	}

	void Close()
	{
		if ( _active is not null ) _active.RemoveClass( "selected" );
		_active = null;
		_selected = "";
		_inspector.DeleteChildren( true );
		_inspector.AddClass( "hidden" );
	}

	public void RefreshTimes()
	{
		for ( int i = 0; i < _ages.Count; i++ ) _ages[i].Text = SuperuserMenuTime.Ago( _times[i] );
	}

	public void ShowRows( List<JsonObject> rows )
	{
		ResetRows();
		SetClass( "hidden", rows.Count == 0 );
		foreach ( var row in rows )
		{
			var button = Row( row );
			if ( Read( row, "id" ) != _selected ) continue;
			// The range is immutable. Retain its event list and scroll position across routine refreshes.
			_active = button;
			button.AddClass( "selected" );
		}
		if ( _active is null && _selected != "" ) Close();
	}

	Sandbox.UI.Panel Row( JsonObject row )
	{
		var id = Read( row, "id" );
		SuperuserButton button = null;
		System.Action pick = () =>
		{
			if ( !_table.Current() ) return;
			if ( id == _selected ) Close();
			else Inspect( button, row );
		};
		button = _list.AddChild( new SuperuserButton( "", "ghost file-row", pick ) );
		var user = Read( row, "avatar" );
		if ( SuperuserSteamId.IsValid( user ) ) button.AddChild( new SuperuserAvatar() ).Show( user );
		var caption = button.AddChild<Sandbox.UI.Panel>( "file-name" );
		Caption( caption, Read( row, "label" ), "live-title" );
		var badge = Read( row, "badge" );
		if ( badge != "" )
		{
			var group = Read( row, "group" );
			var chip = SuperuserStatusBadge.AddCell( caption );
			chip.Tokenize = false;
			chip.Text = badge;
			chip.AddClass( _tones.ContainsKey( group ) ? SBPageActions.Tone( _tones[group] ) : "info" );
		}
		var stats = button.AddChild<Sandbox.UI.Panel>( "file-stats" );
		var ticks = SuperuserUtc.ToDateTime( row["created"].GetValue<long>() ).Ticks;
		_times.Add( ticks );
		_ages.Add( Caption( stats, SuperuserMenuTime.Ago( ticks ), "file-age" ) );
		var duration = Clock( row["duration"].GetValue<double>() );
		Caption( stats, duration + "  ·  " + SuperuserLogsTime.Size( row["bytes"].GetValue<int>() ), "live-time" );
		var quick = button.AddChild<Sandbox.UI.Panel>( "file-quick" );
		_table.InspectorActions( quick, id, true );
		quick.SetClass( "hidden", quick.ChildrenCount == 0 );
		return button;
	}

	void Inspect( Sandbox.UI.Panel button, JsonObject row )
	{
		Close();
		_active = button;
		button.AddClass( "selected" );
		_selected = Read( row, "id" );
		_inspector.RemoveClass( "hidden" );
		var actions = _inspector.AddChild<Sandbox.UI.Panel>( "file-actions" );
		_table.InspectorActions( actions, _selected, false );
		System.Action close = Close;
		actions.AddChild( new SuperuserIconButton( "close", SuperuserLocale.Text( "Close" ), "", close ) );
		var fields = row["fields"] as JsonArray;
		foreach ( var pair in Option( "fields" ).Split( ',' ) )
		{
			var parts = pair.Split( ':' );
			if ( parts.Length != 2 ) continue;
			var key = parts[1];
			var value = "";
			if ( key == "title" ) value = Read( row, "label" );
			else if ( key == "badge" ) value = Read( row, "badge" );
			else if ( key == "date" ) value = SuperuserLogsTime.Exact( SuperuserUtc.ToDateTime( row["created"].GetValue<long>() ).Ticks );
			else if ( key.Length == 1 && key[0] >= '0' && key[0] - '0' < fields.Count ) value = fields[key[0] - '0'].GetValue<string>();
			var line = _inspector.AddChild<Sandbox.UI.Panel>( "file-field" );
			Caption( line, parts[0], "file-key" );
			Caption( line, value == "" ? "Not recorded" : value, "file-value" );
		}
		var heading = Option( "events" );
		if ( heading == "" ) return;
		SuperuserSectionHeader.Add( _inspector, heading );
		var list = _inspector.AddChild<Sandbox.UI.Panel>( "file-events superuser-scroll" );
		list.CanDragScroll = false;
		Events( list, _selected );
	}

	void Events( Sandbox.UI.Panel list, string id )
	{
		var hub = SBHub.Find();
		if ( hub is null ) { SuperuserEmptyState.Add( list, "Host disconnected." ); return; }
		SuperuserEmptyState.Add( list, "" ).Loading( true );
		System.Action<JsonObject> done = reply =>
		{
			if ( !list.IsValid() || list.IsDeleting || id != _selected || !_table.Current() ) return;
			list.DeleteChildren( true );
			var error = Read( reply, "error" );
			if ( error != "" )
			{
				SuperuserEmptyState.Add( list, error );
				System.Action retry = () => { if ( _table.Current() ) { list.DeleteChildren( true ); Events( list, id ); } };
				SuperuserEmptyState.Action( list, SuperuserLocale.Text( "Retry" ), retry );
				return;
			}
			var items = reply["rows"] as JsonArray;
			if ( items.Count == 0 ) SuperuserEmptyState.Add( list, SuperuserLocale.Text( "Nothing here yet" ) );
			var enabled = _table.CanJump();
			foreach ( var item in items ) Event( list, item as JsonObject, id, enabled );
		};
		hub.Records.RequestSnapshot( hub, _node.Module, _node.Arg( "key", 0, "" ), done, _subject + "/" + id );
	}

	void Event( Sandbox.UI.Panel list, JsonObject item, string id, bool enabled )
	{
		var offset = item["offset"].GetValue<double>();
		Sandbox.UI.Panel line;
		if ( enabled )
		{
			System.Action jump = () => { if ( _selected == id ) _table.Jump( id, offset ); };
			line = list.AddChild( new SuperuserButton( "", "ghost file-event", jump ) );
		}
		else line = list.AddChild<Sandbox.UI.Panel>( "file-event" );
		Caption( line, Clock( offset ), "live-time" );
		var text = Caption( line, Read( item, "label" ), "file-event-text" );
		var tone = Read( item, "tone" );
		if ( tone.Length == 7 && tone.StartsWith( "#" ) && SuperuserPrefixColor.ParseHex( tone ) >= 0 ) text.Style.FontColor = SBTint.Ink( tone );
		else if ( tone != "" ) text.AddClass( tone == "cyan" ? "cyan" : SBPageActions.Tone( tone ) );
		if ( enabled ) SuperuserIcons.Add( line, "chevron-right" );
	}
}
