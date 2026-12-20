/// <summary>One request, one authoritative selection and one visibility-filtered roster. No script dispatch or writes.</summary>
public sealed class SBPickerRun : SBHost
{
	SuperuserSettingDefinition _definition;
	SBPickerSpec _spec;
	SBHost _roster;
	SBValue _selected = new SBValue( "set", "" );
	SBValue _context;
	int _steps = 36000;
	int _memory = 2097152;

	public SBPickerRun( SuperuserSettingDefinition definition, string current, SBHost roster )
	{
		_definition = definition;
		_spec = definition.Picker;
		_roster = roster;
		_selected.Fields = new Dictionary<string, SBValue>();
		foreach ( var part in current.Split( ',', ';' ) )
		{
			var id = part.Trim();
			if ( id != "" ) _selected.Fields[id.ToLowerInvariant()] = SBDataValue.Text( id );
		}
	}

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
		if ( name.StartsWith( "math." ) ) return SBMath.Call( name, args );
		if ( name == "picker.contains" )
		{
			var needle = args[1].Text.ToLowerInvariant();
			if ( args[0] == _selected ) return SBDataValue.Bool( _selected.Fields.ContainsKey( needle ) );
			foreach ( var tag in args[0].Items ) if ( tag.Text.ToLowerInvariant() == needle ) return SBDataValue.Bool( true );
			return SBDataValue.Bool( false );
		}
		if ( _roster is not null && (name == "people.count" || name == "people.at" || name == "player.name" || name == "player.id" || name == "player.rank") )
			return _roster.Call( name, args, named );
		throw new Exception( "This call is not available in an asset picker." );
	}

	SBValue Run( SBHandler handler, SBValue first, SBValue second = null, SBValue third = null, SBValue fourth = null )
	{
		var args = new Dictionary<string, SBValue>();
		args[handler.Args[0].Name] = first;
		if ( second is not null ) args[handler.Args[1].Name] = second;
		if ( third is not null ) args[handler.Args[2].Name] = third;
		if ( fourth is not null ) args[handler.Args[3].Name] = fourth;
		var frame = new SBVm();
		var result = frame.Execute( handler, args, this );
		_steps -= frame.Used;
		_memory -= frame.Allocated;
		if ( _steps < 0 || _memory < 0 ) throw new Exception( "Asset picker request budget exceeded." );
		return result;
	}

	List<SBValue> Source( SBValue query, SBValue tab )
	{
		if ( _spec.GetItems is null ) return _spec.Items;
		if ( _context is null )
		{
			_context = new SBValue( "context", "" );
			_context.Fields = new Dictionary<string, SBValue>();
			_context.Fields["key"] = SBDataValue.Text( _definition.Key );
			_context.Fields["selected"] = _selected;
		}
		var result = Run( _spec.GetItems, query, tab, _context ).Items;
		SBPickerItem.CheckList( result );
		return result;
	}

	SBValue Manual( string id )
	{
		if ( _spec.Format is null ) return SBPickerItem.Make( id, id.Substring( id.LastIndexOf( '/' ) + 1 ) );
		var item = Run( _spec.Format, SBDataValue.Text( id ) );
		SBPickerItem.Check( item );
		if ( item.Fields["id"].Text != id ) throw new Exception( "formatManualItem must preserve the entered ID." );
		return item;
	}

	bool Match( SBValue item, SBValue query, string lower, SBValue tab, bool selected )
	{
		if ( _spec.Filter is not null ) return Run( _spec.Filter, item, query, tab, _selected ).Text == "true";
		return SBPickerItem.InTab( tab.Text, SBPickerItem.Field( item, "category" ).Text, selected ) && SBPickerItem.Matches( item, lower );
	}

	// Compute each tab's own result (a provider may use its tab parameter), returning only the active tab's display data.
	public JsonObject Browse( string search, string active )
	{
		if ( !_spec.Custom || !_spec.Tabs.Contains( active ) ) throw new Exception( "Unknown picker tab or source." );
		var result = new JsonObject();
		var rows = new JsonArray();
		var counts = new JsonArray();
		var query = SBDataValue.Text( search );
		var lower = search.Trim().ToLowerInvariant();
		var manual = new Dictionary<string, SBValue>();
		var found = new HashSet<string>();
		foreach ( var name in _spec.Tabs )
		{
			var tab = SBDataValue.Text( name );
			var count = 0;
			found.Clear();
			foreach ( var item in Source( query, tab ) )
			{
				var id = item.Fields["id"].Text.ToLowerInvariant();
				var selected = _selected.Fields.ContainsKey( id );
				if ( selected ) found.Add( id );
				if ( !Match( item, query, lower, tab, selected ) ) continue;
				if ( name == active ) rows.Add( SBPickerItem.Display( item, false ) );
				count++;
			}
			foreach ( var key in _selected.Fields.Keys )
			{
				if ( found.Contains( key ) ) continue;
				if ( !manual.ContainsKey( key ) ) manual[key] = Manual( _selected.Fields[key].Text );
				var item = manual[key];
				if ( !Match( item, query, lower, tab, true ) ) continue;
				if ( name == active ) rows.Add( SBPickerItem.Display( item, true ) );
				count++;
			}
			counts.Add( JsonValue.Create( count ) );
		}
		result["items"] = rows;
		result["counts"] = counts;
		return result;
	}

	// A local catalog can be much larger than the VM list limit. Its display hints never authorize a save.
	public JsonObject Catalog( string search, JsonArray batch, bool manual )
	{
		if ( _spec.Custom || !manual && _spec.Filter is null || batch.Count > SBPickerSpec.Batch ) throw new Exception( "Invalid catalog filter request." );
		var result = new JsonObject();
		var masks = new JsonArray();
		var rows = new JsonArray();
		var query = SBDataValue.Text( search );
		var lower = search.Trim().ToLowerInvariant();
		var tabs = new List<SBValue>();
		foreach ( var tab in _spec.Tabs ) tabs.Add( SBDataValue.Text( tab ) );
		for ( int i = 0; i < batch.Count; i++ )
		{
			var row = SuperuserJson.Item( batch, i, "asset" );
			var id = SuperuserJson.Text( row, "id", 256, "asset" );
			var selected = _selected.Fields.ContainsKey( id.ToLowerInvariant() );
			SBValue item;
			if ( manual )
			{
				if ( !selected ) throw new Exception( "Only stored IDs can be formatted." );
				item = Manual( id );
				rows.Add( SBPickerItem.Display( item, true ) );
			}
			else
			{
				item = SBPickerItem.Make( id, SuperuserJson.Text( row, "label", 128, "asset" ) );
				if ( row.ContainsKey( "icon" ) ) item.Fields["icon"] = SBDataValue.Text( SuperuserJson.Text( row, "icon", 48, "asset" ) );
			}
			var mask = 0;
			for ( int j = 0; j < tabs.Count; j++ ) if ( Match( item, query, lower, tabs[j], selected ) ) mask |= 1 << j;
			masks.Add( JsonValue.Create( mask ) );
		}
		result["masks"] = masks;
		if ( manual ) result["items"] = rows;
		return result;
	}

	void Collect( Dictionary<string, bool> disabled, string query, string tab )
	{
		foreach ( var item in Source( SBDataValue.Text( query ), SBDataValue.Text( tab ) ) )
		{
			var id = item.Fields["id"].Text.ToLowerInvariant();
			if ( !disabled.ContainsKey( id ) || !disabled[id] ) disabled[id] = SBPickerItem.Field( item, "disabled" ).Text == "true";
		}
	}

	// Re-evaluate the provider under the editor's current visibility. A stale ID can always be removed.
	public string Refusal( string next, string query, string active )
	{
		Dictionary<string, bool> disabled = null;
		var seen = new HashSet<string>();
		foreach ( var raw in next.Split( ',' ) )
		{
			if ( raw == "" ) continue;
			var id = raw.ToLowerInvariant();
			if ( !seen.Add( id ) ) return "Choose each ID only once.";
			if ( _selected.Fields.ContainsKey( id ) && _selected.Fields[id].Text == raw ) continue;
			SBPickerItem.Id( raw );
			if ( _spec.Custom )
			{
				if ( disabled is null )
				{
					disabled = new Dictionary<string, bool>();
					if ( _spec.Items is not null ) Collect( disabled, "", "" );
					else
					{
						foreach ( var tab in _spec.Tabs ) Collect( disabled, "", tab );
						if ( query != "" && _spec.Tabs.Contains( active ) ) Collect( disabled, query, active );
					}
				}
				if ( disabled.ContainsKey( id ) )
				{
					if ( disabled[id] ) return "This item is disabled.";
					continue;
				}
				if ( !_definition.AllowManualId ) return "Choose an available item from the picker.";
			}
			if ( _spec.Validate is not null )
			{
				var check = Run( _spec.Validate, SBDataValue.Text( raw ) );
				var error = SBPickerItem.Clean( SBPickerItem.Field( check, "error" ).Text, 128, false, "error" );
				if ( check.Fields["ok"].Text != "true" ) return error == "" ? "Invalid manual ID." : error;
			}
			if ( _spec.Format is not null && SBPickerItem.Field( Manual( raw ), "disabled" ).Text == "true" ) return "This item is disabled.";
		}
		return null;
	}
}
