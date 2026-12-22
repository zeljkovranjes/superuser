/// <summary>Literal module declarations. Expand each wildcard once, never cache a viewer-supplied key.</summary>
public sealed class SBDesignSchema
{
	public Dictionary<string, SBDesignField> Fields = new Dictionary<string, SBDesignField>();
	public Dictionary<string, SBDesign> Presets = new Dictionary<string, SBDesign>();
	public List<string> References = new List<string>();
	public string First = "";
	public string Module = "", Version = "1.0.0";
	public string Marker => Module + "@" + Version;
	public bool Shared;
	public Action<SBDesign> Validate;
	int _declared;

	public static bool ValidName( string name )
	{
		if ( string.IsNullOrWhiteSpace( name ) || name.Length > 40 || name.Trim() != name ) return false;
		var word = false;
		foreach ( var c in name )
		{
			if ( char.IsLetterOrDigit( c ) ) word = true;
			else if ( c != ' ' && c != '-' && c != '\'' ) return false;
		}
		return word;
	}

	public static bool Taken( Dictionary<string, SBDesign> designs, string name )
	{
		var lower = name.ToLowerInvariant();
		foreach ( var key in designs.Keys ) if ( key.ToLowerInvariant() == lower ) return true;
		return false;
	}

	public void Declare( SBNode node )
	{
		try
		{
			var fields = node.Name == "gui.schema";
			string first = null, second = null;
			foreach ( var arg in node.Children )
			{
				// SBChecker folds literal + literal to a literal, not aliases or reads.
				if ( arg.Op != "literal" || arg.Type != "string" ) throw new Exception( "Use literal document declarations." );
				if ( fields || arg.Key == "name" || arg.Key == "" && first is null ) first = arg.Name;
				else second = arg.Name;
			}
			if ( fields ) Add( first );
			else Preset( first, second );
		}
		catch ( Exception error ) { throw new Exception( node.Site.At + error.Message ); }
	}

	public void Add( string declaration )
	{
		var before = _declared;
		foreach ( var part in declaration.Split( ';' ) )
		{
			var field = part.TrimStart();
			if ( field == "" ) continue;
			var equals = field.IndexOf( '=' );
			if ( equals < 1 ) throw new Exception( "Use key:type=default." );
			var parts = field.Substring( 0, equals ).Split( ':' );
			var behaviour = parts[0].StartsWith( "!" );
			var shared = parts[0].StartsWith( "@" );
			var label = (behaviour || shared ? parts[0].Substring( 1 ) : parts[0]).Split( '|' );
			var key = label[0];
			if ( label.Length > 2 || label.Length == 2 && (string.IsNullOrWhiteSpace( label[1] ) || label[1].Length > 80 || label[1].Contains( "," ) || !SBDatasets.ValidText( label[1] )) ) throw new Exception( "Use a short, plain field caption." );
			if ( parts.Length < 2 || key.Length > 128 || ++_declared > 256 ) throw new Exception( "Use up to 256 fields with keys of 1 to 128 characters." );
			var wildcard = false;
			foreach ( var segment in key.Split( '.' ) )
			{
				if ( segment == "*" && !wildcard ) { wildcard = true; continue; }
				if ( segment == "" ) throw new Exception( "Empty document key segment." );
				foreach ( var c in segment ) if ( !char.IsLetterOrDigit( c ) && c != '_' && c != '-' ) throw new Exception( "Invalid document key: " + key );
			}
			var spec = new SBDesignField( parts, field.Substring( equals + 1 ) ) { Behaviour = behaviour, Shared = shared, Caption = label.Length == 2 ? label[1] : "" };
			if ( shared ) Shared = true;
			for ( int i = 0; i < (wildcard ? 32 : 1); i++ )
			{
				var name = wildcard ? key.Replace( "*", i.ToString() ) : key;
				if ( Fields.ContainsKey( name ) ) throw new Exception( "Repeated document field: " + name );
				Fields.Add( name, spec );
				if ( spec.Kind == "design" ) References.Add( name );
			}
		}
		if ( _declared == before ) throw new Exception( "Declare at least one field." );
	}

	public void Preset( string name, string json )
	{
		if ( Fields.Count == 0 ) throw new Exception( "Declare the schema before its presets." );
		if ( Presets.Count >= 10 || !ValidName( name ) || Taken( Presets, name ) ) throw new Exception( "Use up to ten distinct preset names of 1 to 40 letters, digits, spaces or hyphens." );
		Presets.Add( name, Read( json, false ).Local() );
		if ( First == "" ) First = name;
	}

	public SBDesign Initial() => First == "" ? new SBDesign( this ) : Presets[First];

	public SBDesign Import( string json )
	{
		if ( json is null || json.Length > SBDesign.PortableMaximum ) throw new Exception( "A document holds up to 24576 JSON characters plus its export marker." );
		var source = SuperuserJson.Parse( json );
		if ( source.ContainsKey( "$document" ) )
		{
			var marker = SuperuserJson.Text( source, "$document", 69, "document" ).Split( '@' );
			if ( marker.Length != 2 || !SBRegistryWire.Version( marker[1] ) ) throw new Exception( "Invalid document version." );
			if ( marker[0] != Module ) throw new Exception( "This document belongs to a different module." );
			source.Remove( "$document" );
		}
		else if ( json.Length > SBDesign.Maximum ) throw new Exception( "A document holds up to 24576 JSON characters." );
		var local = ReadObject( source, true ).Local();
		if ( source.Count != 0 && local.Values.Count == 0 ) throw new Exception( "No valid document fields for this module." );
		Validate?.Invoke( local );
		return local;
	}

	public SBDesign Read( string json, bool migrate )
	{
		if ( json is null || json.Length > SBDesign.Maximum ) throw new Exception( "A document holds up to 24576 JSON characters." );
		return ReadObject( SuperuserJson.Parse( json ), migrate );
	}

	public SBDesign ReadObject( JsonObject source, bool migrate, bool persisted = false )
	{
		var design = new SBDesign( this );
		var count = source.Count;
		if ( count > 1024 ) throw new Exception( "Use up to 1024 values per document." );
		var normalized = source.ToJsonString();
		if ( normalized.Length > SBDesign.Maximum ) throw new Exception( "Use up to 24576 serialized JSON characters." );
		// ToJsonString escapes embedded quotes. This catches nested values on unknown fields too.
		if ( normalized.Contains( "\":{" ) || normalized.Contains( "\":[" ) ) throw new Exception( "Use a flat object of string fields." );
		// JsonObject's KeyValuePair isn't accessible in Breen. Walk the finite declaration instead.
		var seen = 0;
		foreach ( var key in Fields.Keys )
		{
			if ( seen == count ) break;
			if ( !source.ContainsKey( key ) ) continue;
			seen++;
			var node = source[key];
			string value = null;
			if ( node is JsonValue && node.ToJsonString().StartsWith( "\"" ) ) value = Fields[key].Check( node.GetValue<string>(), migrate );
			if ( value is not null ) design.Values.Add( key, value );
			else if ( !migrate ) throw new Exception( "Invalid value for " + Fields[key].Label( key ) + "." );
		}
		if ( !migrate && seen != count ) throw new Exception( "Unknown document field." );
		if ( !persisted && count > 0 && design.Values.Count == 0 ) throw new Exception( "No valid fields for this module." );
		design.Export();
		return design;
	}
}
