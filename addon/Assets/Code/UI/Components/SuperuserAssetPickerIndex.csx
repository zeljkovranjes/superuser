/// <summary>Index by tab, not by card. Resolve membership before filtering so hidden matches never become manual IDs.</summary>
public sealed class SuperuserAssetPickerIndex
{
	Dictionary<string, List<SuperuserPropAsset>> _results = new Dictionary<string, List<SuperuserPropAsset>>();
	List<string> _tabs;
	List<long> _counts;
	HashSet<string> _found = new HashSet<string>();
	SuperuserPropBlocks _rules;
	SBAssetClient _client;
	List<SuperuserPropAsset> _batch;
	string _key;
	string _query;
	string _lower;
	string _mode;
	string _snapshot;
	float _due;
	int _next;
	int _entry;
	bool _manual;
	bool _filter;
	bool _format;
	bool _live;
	public bool Remote { get; private set; }
	public bool Finished { get; private set; }
	public bool Active => !Finished || _live && Error == "" && RealTime.Now >= _due;
	public string Error { get; private set; } = "";
	public int Revision { get; private set; }

	public SuperuserAssetPickerIndex( SuperuserMenuSetting setting, List<string> tabs )
	{
		_tabs = tabs;
		foreach ( var tab in tabs ) _results[tab] = new List<SuperuserPropAsset>();
		_key = setting.Key;
		Remote = setting.Picker is not null && setting.Catalog == "";
		_live = SuperuserMenuHostRows.Bool( setting.Picker, "live" );
		_filter = SuperuserMenuHostRows.Bool( setting.Picker, "filter" );
		_format = SuperuserMenuHostRows.Bool( setting.Picker, "format" );
		if ( Remote || _filter || _format ) _client = new SBAssetClient();
		if ( !Remote && _client is not null ) _batch = new List<SuperuserPropAsset>();
	}

	public void Cancel()
	{
		if ( _client is not null ) _client.Cancel();
		if ( _batch is not null ) _batch.Clear();
	}

	public void Start( SuperuserPropBlocks rules, string query, string mode )
	{
		Cancel();
		_rules = rules;
		_query = SBChatText.Clean( query, 256 );
		_lower = _query.Trim().ToLowerInvariant();
		_mode = mode;
		_found.Clear();
		foreach ( var list in _results.Values ) list.Clear();
		_counts = null;
		_snapshot = null;
		Finished = false;
		Error = "";
		_next = 0;
		_entry = 0;
		_manual = false;
		_due = RealTime.Now + 0.24f;
	}

	public List<SuperuserPropAsset> Results( string mode ) => _results[mode];
	public int Count( int index ) => _counts is null ? _results[_tabs[index]].Count : (int)_counts[index];

	public void Advance( List<SuperuserPropAsset> source, bool complete, bool online )
	{
		if ( Remote || _filter || _manual && _format )
		{
			try { Fetch( source, complete ); }
			catch ( Exception error )
			{
				Cancel();
				foreach ( var list in _results.Values ) list.Clear();
				_counts = null;
				Error = SBChatText.Clean( error.Message, 256 );
				Finished = true;
			}
			return;
		}
		var stop = DateTime.UtcNow.Ticks + 10000;
		var end = Math.Min( _next + 512, source.Count );
		while ( _next < end )
		{
			var asset = source[_next++];
			if ( Track( asset ) && (online || _lower == "" || asset.Search.Contains( _lower )) ) Add( asset, -1 );
			if ( DateTime.UtcNow.Ticks >= stop ) return;
		}
		if ( !complete || _next < source.Count ) return;
		_manual = true;
		if ( _format ) return;
		foreach ( var entry in _rules.Entries )
		{
			if ( _found.Contains( entry ) || _lower != "" && !entry.ToLowerInvariant().Contains( _lower ) ) continue;
			var name = entry.Substring( entry.LastIndexOf( '/' ) + 1 );
			Add( new SuperuserPropAsset( entry, name ) { Manual = true, Listed = true }, -1 );
		}
		Finished = true;
	}

	bool Track( SuperuserPropAsset asset )
	{
		if ( asset.Key.Length > _rules.Limit ) return false;
		var entry = _rules.Stored( asset.Key );
		if ( entry != "" && !_found.Add( entry ) ) return false;
		asset.Listed = entry != "";
		return true;
	}

	void Add( SuperuserPropAsset asset, int mask )
	{
		if ( !asset.Listed && mask != 0 ) asset.Listed = _rules.Covered( asset.Key );
		for ( int i = 0; i < _tabs.Count; i++ )
			if ( mask < 0 ? SBPickerItem.InTab( _tabs[i], asset.Category, asset.Listed ) : (mask & (1 << i)) != 0 ) _results[_tabs[i]].Add( asset );
	}

	void Fetch( List<SuperuserPropAsset> source, bool complete )
	{
		if ( _client.Pending )
		{
			var reply = _client.Take();
			if ( reply is null ) return;
			if ( Remote )
			{
				_due = RealTime.Now + 3f;
				Finished = true;
				if ( _snapshot == reply ) return;
			}
			var packet = SuperuserJson.Parse( reply );
			if ( packet.ContainsKey( "error" ) ) throw new Exception( SuperuserMenuHostRows.Text( packet, "error" ) );
			if ( Remote )
			{
				_snapshot = reply;
				_counts = SuperuserJson.Longs( packet, "counts", SBPickerSpec.MaxTabs, "picker" );
				if ( _counts.Count != _tabs.Count ) throw new Exception( "The picker changed. Reopen it to refresh." );
				var rows = SuperuserJson.Array( packet, "items", SBVm.MaximumItems + SuperuserSettingDefinition.MaximumListItems, "picker" );
				foreach ( var list in _results.Values ) list.Clear();
				_found.Clear();
				for ( int i = 0; i < rows.Count; i++ )
				{
					var item = SuperuserPropAsset.Display( SuperuserJson.Item( rows, i, "picker" ) );
					if ( Track( item ) ) _results[_mode].Add( item );
				}
				Revision++;
				return;
			}
			var masks = SuperuserJson.Longs( packet, "masks", SBPickerSpec.Batch, "picker" );
			if ( masks.Count != _batch.Count ) throw new Exception( "Incomplete picker results." );
			var formatted = _manual ? SuperuserJson.Array( packet, "items", SBPickerSpec.Batch, "picker" ) : null;
			for ( int i = 0; i < masks.Count; i++ )
			{
				var asset = _manual ? SuperuserPropAsset.Display( SuperuserJson.Item( formatted, i, "picker" ) ) : _batch[i];
				if ( _manual ) asset.Listed = true;
				Add( asset, (int)masks[i] );
			}
			_batch.Clear();
		}
		if ( RealTime.Now < _due ) return;
		if ( Remote ) { _client.Send( _key, _query, _mode, "", false ); return; }
		if ( _next == source.Count && complete ) _manual = true;
		if ( _manual && _entry == _rules.Entries.Count ) { Finished = true; return; }
		if ( !_manual && _next == source.Count ) return;
		var buffer = new StringBuilder();
		buffer.Append( "{\"items\":[" );
		while ( _batch.Count < SBPickerSpec.Batch && (_manual ? _entry < _rules.Entries.Count : _next < source.Count) )
		{
			var asset = _manual ? null : source[_next];
			var id = _manual ? _rules.Entries[_entry] : asset.Key;
			if ( _manual && _found.Contains( id ) ) { _entry++; continue; }
			if ( !_manual && id.Length > _rules.Limit ) { _next++; continue; }
			var row = new JsonObject();
			row["id"] = JsonValue.Create( id );
			if ( !_manual )
			{
				row["label"] = JsonValue.Create( SBChatText.Clean( asset.Title, 128 ) );
				if ( asset.Icon != "" ) row["icon"] = JsonValue.Create( SBPickerItem.Icon( asset.Icon ) );
			}
			var text = row.ToJsonString();
			if ( buffer.Length + text.Length + 3 > SBHub.Chunk ) break;
			if ( _manual ) _entry++;
			else { _next++; if ( !Track( asset ) ) continue; }
			if ( _batch.Count > 0 ) buffer.Append( ',' );
			buffer.Append( text );
			_batch.Add( asset );
		}
		if ( _batch.Count == 0 ) return;
		buffer.Append( "]}" );
		_due = RealTime.Now + 0.14f;
		_client.Send( _key, _query, _mode, buffer.ToString(), _manual );
	}
}
