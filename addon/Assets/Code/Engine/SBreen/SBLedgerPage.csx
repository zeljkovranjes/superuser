/// <summary>A bounded, enumerable page of plain text. Only the host supplies the file and module names.</summary>
public sealed class SBLedgerPage
{
	const int MaxRows = 128;
	const int MaxText = 32768;
	string _file;
	List<string> _keys;
	List<string> _values;

	public SBLedgerPage( SBInstance script, int page )
	{
		var prefix = (script.Registry ? "" : "local-") + "sbreen-ledger";
		_file = prefix + "-" + page;
		var data = script.Persistent( _file, prefix + "-", "-" + page );
		if ( data is null )
		{
			_keys = new List<string>();
			_values = new List<string>();
			return;
		}
		if ( data.Length > MaxText ) throw new Exception( "Ledger page exceeds its storage limit." );
		var root = SuperuserJson.Parse( data );
		SuperuserJson.Fields( root, "keys,values", "Ledger" );
		_keys = SuperuserJson.Texts( root, "keys", MaxRows, 128, "Ledger" );
		_values = SuperuserJson.Texts( root, "values", MaxRows, SBVm.MaximumText, "Ledger" );
		if ( _keys.Count != _values.Count ) throw new Exception( "Incomplete ledger page." );
		var seen = new HashSet<string>();
		foreach ( var key in _keys ) if ( key == "" || !seen.Add( key ) ) throw new Exception( "Invalid ledger key." );
	}

	public SBValue Read( string name, SBValue selector )
	{
		if ( name == "ledger.count" ) return SBDataValue.Int( _keys.Count );
		if ( name == "ledger.key" )
		{
			var index = SuperuserArgumentParser.ReadInteger( selector.Text );
			return SBDataValue.Text( index < 0 || index >= _keys.Count ? "" : _keys[(int)index] );
		}
		if ( name != "ledger.get" ) throw new Exception( "Unknown ledger query." );
		var position = _keys.IndexOf( selector.Text );
		return SBDataValue.Text( position < 0 ? "" : _values[position] );
	}

	// Serialize a prospective change, publishing it in memory only after a journaled write.
	public bool Save( SBInstance script, string key, string value )
	{
		if ( key.Length == 0 || key.Length > 128 || script.State.IsMigrated ) return false;
		var position = _keys.IndexOf( key );
		if ( position < 0 && (value is null || _keys.Count >= MaxRows) ) return false;
		if ( position >= 0 && _values[position] == value ) return true;
		var keys = SuperuserJson.TextArray( _keys );
		var values = SuperuserJson.TextArray( _values );
		if ( value is null ) { keys.RemoveAt( position ); values.RemoveAt( position ); }
		else if ( position < 0 ) { keys.Add( JsonValue.Create( key ) ); values.Add( JsonValue.Create( value ) ); }
		else values[position] = JsonValue.Create( value );
		var root = new JsonObject();
		root["keys"] = keys;
		root["values"] = values;
		// An empty page is a tombstone: deleting it would resurrect the legacy version on restart.
		var data = root.ToJsonString();
		if ( data.Length > MaxText || script.State.WriteModuleData( script.Program.Id, _file, data ) is not null ) return false;
		if ( value is null ) { _keys.RemoveAt( position ); _values.RemoveAt( position ); }
		else if ( position < 0 ) { _keys.Add( key ); _values.Add( value ); }
		else _values[position] = value;
		return true;
	}
}
