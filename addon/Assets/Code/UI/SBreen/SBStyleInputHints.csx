/// <summary>Completion for unfinished styled text. Replace only the token under the caret, not the rest of the tag.</summary>
public sealed class SBStyleInputHints
{
	public List<SBTextEffectInfo> Rows = new List<SBTextEffectInfo>();
	public int Start;
	public int End;
	public bool Head;
	public bool Pair;
	public bool ColorSlot;
	List<SBTextEffectInfo> _catalog = new List<SBTextEffectInfo>();
	string _query;

	public SBStyleInputHints()
	{
		foreach ( var name in SBTextEffects.Names() )
		{
			if ( _catalog.Count >= SuperuserUiLimits.MostChoices ) break;
			var item = SBTextEffects.Find( name );
			// Keep aliases searchable without changing the shared definition.
			if ( item.Name != name || name == "rank" )
				item = new SBTextEffectInfo { Name = name, Category = item.Category, Description = item.Description, Parameters = item.Parameters, Hex = name == "rank" ? "rank" : item.Hex };
			_catalog.Add( item );
		}
	}

	static bool Separator( char c ) => c == ':' || c == '=' || c == ',' || char.IsWhiteSpace( c );

	static int TokenEnd( string text, int at )
	{
		while ( at < text.Length && !Separator( text[at] ) && text[at] != ']' && text[at] != '[' ) at++;
		return at;
	}

	// An escaped [[ is text. A later opening bracket starts a fresh query even in a broken tag.
	public void Find( string text, int caret )
	{
		Rows.Clear();
		Head = false;
		Pair = false;
		ColorSlot = false;
		Start = caret;
		End = caret;
		var open = -1;
		var brace = -1;
		for ( int i = 0; i < caret; i++ )
		{
			var c = text[i];
			if ( c == '[' && i + 1 < caret && text[i + 1] == '[' ) { i++; continue; }
			if ( c == '[' ) { open = i; brace = -1; }
			else if ( c == ']' ) { open = -1; brace = -1; }
			else if ( c == '{' ) brace = i;
			else if ( c == '}' || Separator( c ) ) brace = -1;
		}
		if ( brace >= 0 )
		{
			Start = brace;
			End = caret;
			while ( End < text.Length && (char.IsLetterOrDigit( text[End] ) || text[End] == '_') ) End++;
			if ( End < text.Length && text[End] == '}' ) End++;
			else End = caret;
			_query = text.Substring( Start, caret - Start ).ToLowerInvariant();
			Head = open >= 0 && Start == open + 1;
			Pair = Head && (End == text.Length || text[End] == '[');
			ColorSlot = true;
			Rank( "{rank_color}" );
			return;
		}
		if ( open < 0 ) return;
		while ( Start > open + 1 && !Separator( text[Start - 1] ) ) Start--;
		var stop = caret;
		while ( stop < text.Length && text[stop] != '[' && text[stop] != ']' ) stop++;
		var closed = stop < text.Length && text[stop] == ']';
		End = TokenEnd( text, caret );
		_query = text.Substring( Start, caret - Start ).ToLowerInvariant();
		Head = Start == open + 1;
		if ( Head )
		{
			// Starting a tag before plain text must not consume that text as a suffix.
			if ( !closed ) End = caret;
			Pair = !closed && (End == stop || !Separator( text[End] ) || char.IsWhiteSpace( text[End] ) && !text.Substring( End, stop - End ).Contains( "=" ));
			ColorSlot = _query.StartsWith( "#" );
			if ( ColorSlot ) { Hexes(); return; }
			if ( _query == "/" ) { Offer( "/", "Tag", "Close the innermost style.", "", "" ); return; }
			foreach ( var item in _catalog )
			{
				// An exact classic tag such as rain wins over the longer rainbow.
				if ( item.Name == _query ) Rows.Insert( 0, item );
				else if ( Matches( item.Name ) ) Rows.Add( item );
			}
			if ( _query == "" )
			{
				Rank( "{rank_color}" );
				Offer( "/", "Tag", "Close the innermost style.", "", "" );
			}
			return;
		}

		var tag = text.Substring( open + 1, TokenEnd( text, open + 1 ) - open - 1 ).ToLowerInvariant();
		var delimiter = text[Start - 1];
		var key = "";
		if ( delimiter == '=' )
		{
			var k = Start - 1;
			while ( k > open + 1 && !Separator( text[k - 1] ) ) k--;
			key = text.Substring( k, Start - 1 - k ).ToLowerInvariant();
		}
		var args = SBTextEffects.Parameters( tag );
		if ( key == "color" || key == "colors" || key == "from" || key == "to" || key == "solid" || key == "hex" ||
			(delimiter == ':' || delimiter == ',') && (args.StartsWith( ":" ) || tag == "solid" || tag == "color" || tag == "hex") )
		{
			ColorSlot = true;
			Rank( "rank" );
			Rank( "{rank_color}" );
			Hexes();
			foreach ( var item in _catalog ) if ( item.Category == "Colors" && item.Hex != "" && Matches( item.Name ) ) Rows.Add( item );
			if ( key != "" ) return;
		}
		if ( key == "dir" || key == "direction" )
		{
			Offer( "left", "Direction", "From right to left.", "", "" );
			Offer( "right", "Direction", "From left to right.", "", "" );
			if ( tag == "gradient" || tag == "scroll" )
			{
				Offer( "top", "Direction", "From bottom to top.", "", "" );
				Offer( "bottom", "Direction", "From top to bottom.", "", "" );
			}
			return;
		}
		if ( key == "amplitude" ) key = "amp";
		if ( key == "speed" || key == "intensity" || key == "amp" || key == "weight" || key == "field" )
		{
			var values = key == "intensity" ? "1 0.75 0.5 0.25 0" : "1 1.5 2 0.5 0 4 8";
			if ( key == "weight" ) values = "800 900 700 600 500 400";
			if ( key == "field" ) values = "40 16 32 48 64";
			foreach ( var value in values.Split( ' ' ) ) Offer( value, "Value", Help( key ), "", "" );
			return;
		}
		if ( key != "" || args == "" ) return;
		var other = (text.Substring( open, Start - open ) + " " + text.Substring( End, stop - End )).ToLowerInvariant();
		foreach ( var example in args.Split( ' ' ) )
		{
			var equals = example.IndexOf( '=' );
			if ( equals <= 0 ) continue;
			var name = example.Substring( 0, equals );
			if ( other.Contains( " " + name + "=" ) || other.Contains( ":" + name + "=" ) ) continue;
			Offer( name + "=", "Parameter", Help( name ), example.Substring( equals + 1 ), "" );
		}
		if ( End < text.Length && text[End] == '=' ) End++;
	}

	static string Help( string name )
	{
		if ( name == "color" ) return "Use rank, a color name or a hex value.";
		if ( name == "dir" ) return "Choose the direction of the effect.";
		if ( name == "speed" ) return "Animation speed, from 0 to 8.";
		if ( name == "amp" ) return "Movement in pixels, from 0 to 8.";
		if ( name == "intensity" ) return "Effect strength, from 0 to 1.";
		if ( name == "weight" ) return "Font weight, from 400 to 900.";
		if ( name == "field" ) return "Movement field width, from 1 to 64 letters.";
		return "Set " + name + ".";
	}

	bool Matches( string value ) => _query == "" || value.StartsWith( _query );

	void Offer( string text, string kind, string help, string args, string hex )
	{
		if ( Matches( text ) ) Rows.Add( new SBTextEffectInfo { Name = text, Category = kind, Description = help, Parameters = args, Hex = hex } );
	}

	void Rank( string text )
	{
		Offer( text, "Variable", "Follow the current rank color.", "", "rank" );
	}

	void Hexes()
	{
		if ( SuperuserPrefixColor.ParseHex( _query ) >= 0 ) Offer( _query, "Color", "Use this hex value.", "", _query );
		foreach ( var hex in new[] { "#ff4d4d", "#f9cb28", "#ff0055", "#79d9cc" } )
			if ( hex != _query ) Offer( hex, "Color", "Use a solid hex color.", "", hex );
	}
}
