/// <summary>Preflight escape growth and combined nesting before allocating the output.</summary>
public static class SBDatasetJsonWriter
{
	static int QuotedSize( string value )
	{
		var size = 2;
		foreach ( var c in value ) size += c < ' ' ? 6 : c == '\\' || c == '"' ? 2 : 1;
		return size;
	}

	static void Quote( StringBuilder output, string value )
	{
		output.Append( '"' );
		foreach ( var c in value )
		{
			if ( c < ' ' ) output.Append( "\\u00" ).Append( "0123456789abcdef"[c / 16] ).Append( "0123456789abcdef"[c % 16] );
			else
			{
				if ( c == '"' || c == '\\' ) output.Append( '\\' );
				output.Append( c );
			}
		}
		output.Append( '"' );
	}

	public static string Encode( SBValue value )
	{
		if ( SBChecker.Number( value.Kind ) ) return SuperuserArgumentParser.Format( SBDatasets.DecimalValue( value.Text ) );
		if ( value.Kind == "bool" )
		{
			if ( value.Text != "true" && value.Text != "false" ) throw new Exception( "Invalid boolean." );
			return value.Text;
		}
		SBDatasets.CheckSize( QuotedSize( value.Text ) );
		var output = new StringBuilder();
		Quote( output, value.Text );
		return output.ToString();
	}

	public static string Strings( List<string> keys, List<string> values )
	{
		SBDatasets.CheckCount( values.Count );
		var size = 2 + Math.Max( 0, values.Count - 1 );
		for ( var i = 0; i < values.Count; i++ )
		{
			size += QuotedSize( values[i] );
			if ( keys is not null ) size += QuotedSize( keys[i] ) + 1;
			SBDatasets.CheckSize( size );
		}
		var output = new StringBuilder();
		output.Append( keys is null ? '[' : '{' );
		for ( var i = 0; i < values.Count; i++ )
		{
			if ( i > 0 ) output.Append( ',' );
			if ( keys is not null )
			{
				Quote( output, keys[i] );
				output.Append( ':' );
			}
			Quote( output, values[i] );
		}
		output.Append( keys is null ? ']' : '}' );
		return output.ToString();
	}

	public static string Edit( SBDatasetJson root, string name, List<SBValue> args )
	{
		var source = args[0].Text;
		var obj = name == "json.set" || name == "json.remove";
		root.Expect( obj ? "object" : "array" );
		var count = root.Children.Count;
		var index = obj ? root.Keys.IndexOf( args[1].Text ) : name == "json.append" ? -1 : SBDatasets.Index( args[1], count );
		if ( name == "json.remove" || name == "json.remove_at" )
		{
			if ( index < 0 ) return source;
			var from = index == 0 ? root.Children[index].MemberStart : root.Children[index - 1].End;
			var until = index == 0 && count > 1 ? root.Children[1].MemberStart : root.Children[index].End;
			return source.Remove( from, until - from );
		}

		var fragment = args[args.Count - 1].Text;
		var item = SBDatasetJson.Require( fragment );
		if ( item.Depth >= SBDatasetJson.MaximumDepth ) throw new Exception( "JSON nesting exceeds eight containers." );
		var replaced = index < 0 ? null : root.Children[index];
		SBDatasets.CheckCount( root.Items + item.Items + (replaced is null ? 1 : -replaced.Items) );
		var start = replaced is null ? root.End - 1 : replaced.Start;
		var end = replaced is null ? start : replaced.End;
		var comma = replaced is null && count > 0;
		var key = replaced is null && obj ? args[1].Text : null;
		var size = source.Length - (end - start) + item.End - item.Start;
		if ( comma ) size++;
		if ( key is not null ) size += QuotedSize( key ) + 1;
		SBDatasets.CheckSize( size );
		var output = new StringBuilder();
		output.Append( source, 0, start );
		if ( comma ) output.Append( ',' );
		if ( key is not null )
		{
			Quote( output, key );
			output.Append( ':' );
		}
		output.Append( fragment, item.Start, item.End - item.Start );
		output.Append( source, end, source.Length - end );
		return output.ToString();
	}
}
