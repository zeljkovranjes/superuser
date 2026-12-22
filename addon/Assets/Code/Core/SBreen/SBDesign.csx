/// <summary>A sparse document. Unset values follow the module's declared defaults.</summary>
public sealed class SBDesign
{
	public const int Maximum = 24576;
	public const int PortableMaximum = Maximum + 84;
	public Dictionary<string, string> Values = new Dictionary<string, string>();
	SBDesignSchema _schema;

	public SBDesign( SBDesignSchema schema ) { _schema = schema; }

	public string Get( string key )
	{
		if ( Values.ContainsKey( key ) ) return Values[key];
		return _schema.Fields.ContainsKey( key ) ? _schema.Fields[key].Default : "";
	}

	public SBDesign Copy() => new SBDesign( _schema ) { Values = new Dictionary<string, string>( Values ) };

	public bool Same( SBDesign other )
	{
		if ( other == this ) return true;
		if ( other is null || Values.Count != other.Values.Count ) return false;
		foreach ( var key in Values.Keys ) if ( !other.Values.ContainsKey( key ) || Values[key] != other.Values[key] ) return false;
		return true;
	}

	// Presets contribute appearance only, even if an old preset explicitly sets a rule.
	// Preserve absence too: a missing behaviour field follows its declared default.
	public SBDesign WithBehaviour( SBDesign rules )
	{
		var result = new SBDesign( _schema );
		foreach ( var key in Values.Keys ) if ( !_schema.Fields[key].Behaviour && !_schema.Fields[key].Shared ) result.Values.Add( key, Values[key] );
		foreach ( var key in rules.Values.Keys ) if ( _schema.Fields[key].Behaviour || _schema.Fields[key].Shared ) result.Values.Add( key, rules.Values[key] );
		return result;
	}

	public string BehaviourChanges( SBDesign next )
	{
		var keys = new List<string>();
		foreach ( var key in Values.Keys )
			if ( _schema.Fields[key].Behaviour && Values[key] != next.Get( key ) ) keys.Add( _schema.Fields[key].Label( key ) );
		foreach ( var key in next.Values.Keys )
			if ( _schema.Fields[key].Behaviour && !Values.ContainsKey( key ) && Get( key ) != next.Values[key] ) keys.Add( _schema.Fields[key].Label( key ) );
		return string.Join( ",", keys );
	}

	public bool SamePart( SBDesign other, bool shared )
	{
		if ( other is null ) return false;
		if ( !_schema.Shared ) return shared || Same( other );
		foreach ( var key in Values.Keys )
			if ( _schema.Fields[key].Shared == shared && (!other.Values.ContainsKey( key ) || other.Values[key] != Values[key]) ) return false;
		foreach ( var key in other.Values.Keys )
			if ( _schema.Fields[key].Shared == shared && !Values.ContainsKey( key ) ) return false;
		return true;
	}

	public SBDesign Local()
	{
		if ( !_schema.Shared ) return this;
		var result = new SBDesign( _schema );
		foreach ( var key in Values.Keys ) if ( !_schema.Fields[key].Shared ) result.Values.Add( key, Values[key] );
		return result;
	}

	public SBDesign Assignments()
	{
		var result = new SBDesign( _schema );
		if ( _schema.Shared ) foreach ( var key in Values.Keys ) if ( _schema.Fields[key].Shared ) result.Values.Add( key, Values[key] );
		return result;
	}

	public SBDesign WithAssignments( SBDesign assignments )
	{
		if ( !_schema.Shared ) return this;
		var result = Local();
		foreach ( var key in assignments.Values.Keys ) if ( _schema.Fields[key].Shared ) result.Values[key] = assignments.Values[key];
		return result;
	}

	public SBDesign Rename( string oldName, string newName )
	{
		SBDesign result = null;
		foreach ( var key in _schema.References )
		{
			if ( !_schema.Fields[key].Shared || Get( key ) != oldName ) continue;
			result ??= Copy();
			result.Values[key] = newName;
		}
		return result ?? this;
	}

	// A module can group a design reference with arbitrary identifying fields in the same row.
	public string Usage( string name )
	{
		if ( !_schema.Shared || string.IsNullOrEmpty( name ) ) return "";
		var uses = new List<string>();
		foreach ( var key in _schema.References )
		{
			if ( !_schema.Fields[key].Shared || Get( key ) != name ) continue;
			var prefix = key.Substring( 0, key.LastIndexOf( '.' ) + 1 );
			var label = "";
			if ( prefix != "" ) foreach ( var other in Values.Keys )
			{
				if ( !other.StartsWith( prefix ) || !_schema.Fields[other].Shared || _schema.Fields[other].Kind == "design" || Values[other] == "" ) continue;
				if ( label != "" ) label += " ";
				label += Values[other];
			}
			uses.Add( label == "" ? _schema.Fields[key].Label( key ) : label );
		}
		return string.Join( ", ", uses );
	}

	public void Validate()
	{
		Local().Export();
		if ( _schema.Shared ) Assignments().Export();
	}

	public JsonObject Object()
	{
		if ( Values.Count > 1024 ) throw new Exception( "A document holds up to 1024 values." );
		var json = new JsonObject();
		foreach ( var key in Values.Keys ) json[key] = JsonValue.Create( Values[key] );
		return json;
	}

	public string Export()
	{
		var text = Object().ToJsonString();
		if ( text.Length > Maximum ) throw new Exception( "A document holds up to 24576 serialized JSON characters." );
		return text;
	}

	public void Set( string key, string value )
	{
		if ( !_schema.Fields.ContainsKey( key ) ) throw new Exception( "Unknown document field." );
		var checkedValue = _schema.Fields[key].Check( value, true, true );
		if ( checkedValue is null || !SBDatasets.ValidText( checkedValue ) ) throw new Exception( _schema.Fields[key].Error( key, value ) );
		Values[key] = checkedValue;
	}

	static int Row( string key, string group )
	{
		if ( !key.StartsWith( group ) ) return -1;
		var stop = key.IndexOf( '.', group.Length );
		if ( stop <= group.Length || stop > group.Length + 2 ) return -1;
		var id = key.Substring( group.Length, stop - group.Length );
		if ( !SuperuserArgumentParser.IsInteger( id ) ) return -1;
		var index = (int)SuperuserArgumentParser.ReadInteger( id );
		return index >= 0 && index < 32 && index.ToString() == id ? index : -1;
	}

	// Remap explicit cells in one pass over the original. No default cells are materialized.
	public SBDesign Rows( string op, string source, string destination )
	{
		if ( source == "" || !source.EndsWith( "." ) ) throw new Exception( "Choose a row prefix ending in a dot." );
		var next = new SBDesign( _schema );
		if ( op == "copy" || op == "clear" )
		{
			if ( op == "clear" ) destination = source;
			if ( !destination.EndsWith( "." ) ) throw new Exception( "Choose a destination prefix." );
			foreach ( var key in Values.Keys )
			{
				if ( !key.StartsWith( destination ) ) next.Values[key] = Values[key];
				if ( op == "copy" && key.StartsWith( source ) ) next.Set( destination + key.Substring( source.Length ), Values[key] );
			}
			return next;
		}
		var group = source.Substring( 0, source.Substring( 0, source.Length - 1 ).LastIndexOf( '.' ) + 1 );
		var from = Row( source, group );
		var to = op == "remove" ? 31 : Row( destination, group );
		if ( from < 0 || to < 0 || source != group + from + "." || op == "move" && destination != group + to + "." ) throw new Exception( "Choose rows 0 to 31 in the same group." );
		foreach ( var key in Values.Keys )
		{
			var row = Row( key, group );
			if ( row == from && op == "remove" ) continue;
			var at = row == from ? to : row > from && row <= to ? row - 1 : row < from && row >= to ? row + 1 : row;
			if ( row == at ) next.Values[key] = Values[key];
			else next.Set( group + at + key.Substring( key.IndexOf( '.', group.Length ) ), Values[key] );
		}
		return next;
	}
}
