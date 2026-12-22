/// <summary>Checked once per design. The hot path depends only on slot indices and typed cell revisions.</summary>
public sealed class SBGuiLink
{
	public int Index;
	int _source = -1, _ink = -1, _rank = -1, _fallback = -1, _color = -1, _when = -1;
	string _test, _match, _missing, _format, _key;
	SBGuiRoute _list;
	int _against = -1;
	bool _upper;
	double _maximum, _colorMax, _low, _high, _threshold;
	List<string> _words;
	List<int> _slots;
	Dictionary<string, string> _regular, _opposite;
	int _shift = -1;
	Dictionary<string, string> _offset, _reverse;

	static string Option( Dictionary<string, SBValue> named, string key, string other = "" ) => named.ContainsKey( key ) ? named[key].Text : other;

	void Template( SBGuiPlan plan, string source, string max )
	{
		_words = new List<string>();
		_slots = new List<int>();
		var start = 0;
		for ( int i = 0; i < 16; i++ )
		{
			var a = source.IndexOf( '{', start );
			if ( a < 0 ) break;
			var b = source.IndexOf( '}', a + 1 );
			if ( b < 0 ) break;
			var key = source.Substring( a + 1, b - a - 1 );
			var word = source.Substring( start, a - start );
			_words.Add( key == "max" ? word + max : word );
			_slots.Add( key == "max" ? -1 : plan.Slot( key == "value" ? _key : key ) );
			start = b + 1;
		}
		_words.Add( source.Substring( start ) );
	}

	static double Pixels( Dictionary<string, string> style, string key )
	{
		if ( style is null || !style.ContainsKey( key ) || !style[key].EndsWith( "px" ) ) throw new Exception( "Set left and width in pixels before gui.flip." );
		var text = style[key];
		return SuperuserArgumentParser.ReadNumber( text.Substring( 0, text.Length - 2 ) );
	}

	public void Declare( SBGuiPlan plan, SBGuiNode node, string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		var key = args[0].Text;
		if ( name == "gui.shift" )
		{
			var delta = SuperuserArgumentParser.ReadNumber( args[1].Text );
			var down = SuperuserArgumentParser.ReadNumber( Option( named, "down", "0" ) );
			var grow = SuperuserArgumentParser.ReadNumber( Option( named, "grow", "0" ) );
			if ( _shift >= 0 || Math.Abs( delta ) > 1024 || Math.Abs( down ) > 1024 || Math.Abs( grow ) > 1024 ) throw new Exception( "Use one shift of up to 1024 pixels." );
			_shift = plan.Slot( key );
			_regular ??= node.Inline;
			_offset = Offset( _regular, delta, down, grow );
			if ( _opposite is not null ) _reverse = Offset( _opposite, delta, down, grow );
			return;
		}
		if ( name == "gui.flip" )
		{
			var side = key == "left" ? -1 : key == "right" ? 1 : 0;
			var extent = (float)SuperuserArgumentParser.ReadNumber( args[1].Text );
			if ( _shift >= 0 ) throw new Exception( "Apply gui.flip before gui.shift." );
			if ( side == 0 || _opposite is not null || extent < 0 || extent > 4096 || plan.Side != 0 && (plan.Side != side || plan.Extent != extent) )
				throw new Exception( "Use a consistent flip side and extent (0–4096) across one surface." );
			if ( Option( named, "fixed" ) != "true" )
			{
				plan.Side = side;
				plan.Extent = extent;
			}
			_regular = node.Inline;
			if ( Option( named, "inside" ) == "true" )
			{
				if ( _regular is null ) throw new Exception( "Use gui.css before flipping contents." );
				_opposite = new Dictionary<string, string>( _regular );
				Oppose( _opposite, "left", "right" );
				if ( node.Kind != "gui.box" && _opposite.ContainsKey( "justify-content" ) )
				{
					var align = _opposite["justify-content"];
					if ( align == "flex-start" || align == "flex-end" ) _opposite["justify-content"] = align == "flex-start" ? "flex-end" : "flex-start";
				}
				if ( _opposite.ContainsKey( "flex-direction" ) && _opposite["flex-direction"] == "row" ) _opposite["flex-direction"] = "row-reverse";
				if ( side < 0 ) { var original = _regular; _regular = _opposite; _opposite = original; }
				return;
			}
			var x = -Pixels( _regular, "left" ) - Pixels( _regular, "width" );
			if ( Math.Abs( x ) > 4096 ) throw new Exception( "Reflected item exceeds the position limit." );
			_opposite = new Dictionary<string, string>( _regular );
			_opposite["left"] = SuperuserArgumentParser.Format( x ) + "px";
			if ( node.Kind == "gui.line" )
			{
				var turn = _regular["transform"];
				_opposite["transform"] = "rotate(" + SuperuserArgumentParser.Format( -SuperuserArgumentParser.ReadNumber( turn.Substring( 7, turn.Length - 11 ) ) ) + "deg)";
			}
			return;
		}
		if ( name == "gui.showIf" && _when < 0 )
		{
			_when = plan.Slot( key );
			_test = args[1].Text;
			_match = args.Count > 2 ? args[2].Text : "";
			if ( _test == "above" || _test == "below" )
			{
				if ( !SuperuserArgumentParser.IsNumber( _match ) ) throw new Exception( "Use a numeric visibility threshold." );
				_threshold = SuperuserArgumentParser.ReadNumber( _match );
			}
			else if ( _test == "contains" ) _list = new SBGuiRoute { List = true, Match = _match };
			else if ( _test == "belowKey" ) _against = plan.Slot( _match );
			else if ( _test != "present" && _test != "truthy" && _test != "equals" ) throw new Exception( "Unknown visibility test." );
			return;
		}
		if ( name == "gui.tint" && _color < 0 )
		{
			_color = plan.Slot( key );
			_low = SuperuserPrefixColor.ParseHex( args[1].Text );
			_high = SuperuserPrefixColor.ParseHex( args[2].Text );
			_colorMax = SuperuserArgumentParser.ReadNumber( args[3].Text );
			if ( _low < 0 || _high < 0 || _colorMax <= 0 ) throw new Exception( "Use hex colors and a positive maximum." );
			return;
		}
		if ( name != "gui.bind" || _key is not null ) throw new Exception( "Do not repeat bindings on the same item." );
		_key = key;
		if ( node.Kind != "gui.text" ) _source = plan.Slot( key );
		_missing = Option( named, "missing", "—" );
		_format = Option( named, "format", "plain" );
		_upper = Option( named, "upper" ) == "true";
		var maximum = Option( named, "maximum", "100" );
		_maximum = SuperuserArgumentParser.ReadNumber( maximum );
		if ( _maximum <= 0 ) throw new Exception( "Use a positive maximum." );
		if ( node.Kind == "gui.text" ) Template( plan, node.Text, maximum );
		else if ( node.Kind == "gui.styled" )
		{
			if ( Option( named, "rank" ) != "" ) _rank = plan.Slot( named["rank"].Text );
			if ( Option( named, "ink" ) != "" ) _ink = plan.Slot( named["ink"].Text );
			if ( Option( named, "fallback" ) != "" ) _fallback = plan.Slot( named["fallback"].Text );
		}
		else if ( node.Kind != "gui.progress" && node.Kind != "gui.ring" && node.Kind != "gui.segments" ) throw new Exception( "Bind a label or meter." );
	}

	static Dictionary<string, string> Offset( Dictionary<string, string> style, double amount, double down, double grow )
	{
		if ( style is null ) throw new Exception( "Position the item before applying gui.shift." );
		var key = style.ContainsKey( "left" ) ? "left" : "right";
		var result = new Dictionary<string, string>( style );
		if ( amount != 0 ) result[key] = SuperuserArgumentParser.Format( Math.Clamp( Pixels( style, key ) + amount, -4096.0, 4096.0 ) ) + "px";
		if ( down != 0 ) result["top"] = SuperuserArgumentParser.Format( Math.Clamp( Pixels( style, "top" ) + down, -4096.0, 4096.0 ) ) + "px";
		if ( grow != 0 && style.ContainsKey( "width" ) && style["width"].EndsWith( "px" ) )
			result["width"] = SuperuserArgumentParser.Format( Math.Clamp( Pixels( style, "width" ) + grow, 1.0, 4096.0 ) ) + "px";
		return result;
	}

	static void Oppose( Dictionary<string, string> css, string a, string b )
	{
		var first = css.ContainsKey( a ) ? css[a] : null;
		if ( css.ContainsKey( b ) ) css[a] = css[b];
		else css.Remove( a );
		if ( first is null ) css.Remove( b );
		else css[b] = first;
	}

	bool Visible( SBPublicCell cell, SBGuiSlots input )
	{
		if ( cell.Text == "" ) return false;
		if ( _test == "present" ) return true;
		if ( _test == "truthy" ) return cell.Text != "false" && cell.Text != "0";
		if ( _test == "equals" ) return cell.Text == _match;
		if ( _list is not null ) return _match != "" && !_match.Contains( ',' ) && _list.Position( cell.Text ) >= 0;
		if ( _against >= 0 ) return cell.Numeric && input.Values[_against].Numeric && cell.Number < input.Values[_against].Number;
		return cell.Numeric && (_test == "below" ? cell.Number < _threshold : cell.Number > _threshold);
	}

	string Word( SBGuiSlots input, int index )
	{
		var cell = input.Values[index];
		if ( cell.Text == "" ) return _missing;
		if ( !cell.Numeric || _format == "plain" || input.Plan.Keys[index] == "name" ) return cell.Text;
		var n = cell.Number;
		if ( _format == "whole" ) return SuperuserArgumentParser.Format( Math.Round( n ) );
		if ( _format == "decimal" ) return SuperuserArgumentParser.Format( Math.Round( n * 10 ) / 10 );
		if ( _format == "percent" ) return SuperuserArgumentParser.Format( Math.Round( n * 100 / _maximum ) ) + "%";
		if ( _format == "time" && n >= 0 && n <= 1000000000 ) return SuperuserDuration.Span( (long)n );
		return cell.Text;
	}

	string Words( SBGuiSlots input )
	{
		if ( _slots.Count == 0 ) return _words[0];
		if ( _slots.Count == 1 && _slots[0] >= 0 && _words[0] == "" && _words[1] == "" ) return Word( input, _slots[0] );
		var result = new StringBuilder();
		for ( int i = 0; i < _slots.Count; i++ )
		{
			result.Append( _words[i] );
			if ( _slots[i] >= 0 ) result.Append( Word( input, _slots[i] ) );
			if ( result.Length >= 4096 ) break;
		}
		if ( result.Length < 4096 ) result.Append( _words[_slots.Count] );
		return SBChatText.Clean( result.ToString(), 4096 );
	}

	public bool Update( SBGuiNode node, SBGuiSlots input )
	{
		var changed = input.Changed;
		var moved = _opposite is not null && (input.Turned || input.Fresh) || _shift >= 0 && changed[_shift];
		if ( moved )
		{
			var reverse = _opposite is not null && input.Flipped;
			if ( _shift >= 0 && input.Values[_shift].Text == "" ) node.Inline = reverse ? _reverse : _offset;
			else node.Inline = reverse ? _opposite : _regular;
		}
		var dirty = input.Fresh || _source >= 0 && changed[_source] || _ink >= 0 && changed[_ink] || _rank >= 0 && changed[_rank] || _fallback >= 0 && changed[_fallback];
		if ( !dirty && _slots is not null ) for ( int i = 0; i < _slots.Count; i++ ) if ( _slots[i] >= 0 && changed[_slots[i]] ) { dirty = true; break; }
		var tint = _color >= 0 && changed[_color];
		if ( tint )
		{
			var cell = input.Values[_color];
			node.Tint = cell.Numeric ? SuperuserPrefixColor.Mix( _low, _high, Math.Clamp( cell.Number / _colorMax, 0.0, 1.0 ) ) : _high;
		}
		if ( !dirty && (_when < 0 || !changed[_when]) && (_against < 0 || !changed[_against]) ) return moved || tint;
		node.Hidden = _when >= 0 && !Visible( input.Values[_when], input );
		if ( _words is not null )
		{
			var words = Words( input );
			node.Text = _upper ? words.ToUpperInvariant() : words;
			return true;
		}
		if ( _source < 0 ) return true;
		var source = input.Values[_source];
		if ( node.Kind == "gui.styled" )
		{
			node.Hint = _ink < 0 ? "" : input.Values[_ink].Text;
			node.RankInk = _rank < 0 ? "" : input.Values[_rank].Text;
			node.Combined = _key == "styledLabel";
			node.Text = source.Text;
			if ( node.Text == "" && _fallback >= 0 ) node.Text = input.Values[_fallback].Text.Replace( "[", "[[" ).Replace( "^", "^^" );
			if ( node.Text == "" ) node.Hidden = true;
		}
		else
		{
			node.Missing = !source.Numeric;
			if ( node.Missing ) { node.Text = _missing; if ( _missing == "" ) node.Hidden = true; }
			else node.Value = Math.Clamp( source.Number / _maximum, 0.0, 1.0 );
		}
		return true;
	}
}
