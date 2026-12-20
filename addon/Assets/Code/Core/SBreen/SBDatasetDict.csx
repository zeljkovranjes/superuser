/// <summary>A string dictionary is an ordinary JSON object with only string values. Keys use ordinal equality.</summary>
public static class SBDatasetDict
{
	static bool Valid( SBDatasetJson root )
	{
		if ( root is null || root.Kind != "object" ) return false;
		foreach ( var child in root.Children ) if ( child.Kind != "string" ) return false;
		return true;
	}

	public static string Zip( List<string> keys, List<string> values )
	{
		if ( keys.Count != values.Count ) throw new Exception( "Dictionary keys and values must have the same length." );
		var seen = new HashSet<string>();
		foreach ( var key in keys ) if ( !seen.Add( key ) ) throw new Exception( "Duplicate dictionary key." );
		return SBDatasetJsonWriter.Strings( keys, values );
	}

	static Dictionary<string, int> Positions( List<string> keys )
	{
		var positions = new Dictionary<string, int>();
		for ( var i = 0; i < keys.Count; i++ ) positions.Add( keys[i], i );
		return positions;
	}

	public static SBValue Call( string name, List<SBValue> args )
	{
		if ( name == "dict.zip" ) return SBDataValue.Text( Zip( SBDatasets.Fields( args[0].Text ), SBDatasets.Fields( args[1].Text ) ) );
		var root = SBDatasetJson.Parse( args[0].Text );
		if ( name == "dict.valid" ) return SBDataValue.Bool( Valid( root ) );
		if ( !Valid( root ) ) throw new Exception( "Expected a JSON dictionary of strings." );
		var keys = root.Keys;
		if ( name == "dict.get" )
		{
			var found = keys.IndexOf( args[1].Text );
			if ( found >= 0 ) return SBDataValue.Text( root.Children[found].Value );
			return SBDataValue.Text( args.Count > 2 ? args[2].Text : "" );
		}
		if ( name == "dict.values" ) return SBDataValue.Text( SBDatasets.Pack( root.Strings() ) );
		var key = args[1].Text;
		if ( name == "dict.select" )
		{
			var positions = Positions( keys );
			var requested = SBDatasets.Fields( key );
			var selected = new List<string>();
			foreach ( var field in requested )
			{
				if ( !positions.ContainsKey( field ) ) throw new Exception( "Missing dictionary key." );
				selected.Add( root.Children[positions[field]].Value );
			}
			return SBDataValue.Text( Zip( requested, selected ) );
		}
		var values = root.Strings();
		if ( name == "dict.merge" )
		{
			var right = SBDatasetJson.Parse( key );
			if ( !Valid( right ) ) throw new Exception( "Expected a JSON dictionary of strings." );
			var positions = Positions( keys );
			for ( var i = 0; i < right.Keys.Count; i++ )
			{
				var field = right.Keys[i];
				if ( positions.ContainsKey( field ) ) values[positions[field]] = right.Children[i].Value;
				else
				{
					SBDatasets.CheckCount( keys.Count + 1 );
					keys.Add( field );
					values.Add( right.Children[i].Value );
				}
			}
		}
		else
		{
			var index = keys.IndexOf( key );
			if ( name == "dict.rename" )
			{
				if ( index < 0 || keys.Contains( args[2].Text ) ) throw new Exception( "Expected an existing key and an unused new key." );
				keys[index] = args[2].Text;
			}
			else if ( name == "dict.set" || name == "dict.increment" )
			{
				var value = args[2].Text;
				if ( name == "dict.increment" )
				{
					var sum = SBDatasets.DecimalValue( value ) + (index < 0 ? 0.0 : SBDatasets.DecimalValue( values[index] ));
					if ( !double.IsFinite( sum ) || Math.Abs( sum ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Dictionary counter out of range." );
					value = SuperuserArgumentParser.Format( sum );
				}
				if ( index >= 0 ) values[index] = value;
				else
				{
					SBDatasets.CheckCount( keys.Count + 1 );
					keys.Add( key );
					values.Add( value );
				}
			}
			else throw new Exception( "Unknown dictionary operation." );
		}
		return SBDataValue.Text( SBDatasetJsonWriter.Strings( keys, values ) );
	}
}
