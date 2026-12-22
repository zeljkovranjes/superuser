/// <summary>Single-pass expansion. Values cannot introduce further placeholders or executable markup.</summary>
public static class SBGuiBinding
{
	public static string Value( SBGuiRun run, string key )
	{
		if ( key.Length == 0 || key.Length > 129 ) return "";
		if ( run.Workbench ) return run.State.Get( "sample:" + key );
		if ( key == "distance" || key == "aimed" || key == "clear" ) return run.Projection?.Invoke( key ) ?? "";
		return run.ReadValue( key );
	}

	public static string Format( SBGuiRun run, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		var text = args[0].Text;
		if ( text.IndexOf( '{' ) < 0 ) return text;
		var key = args.Count > 1 ? args[1].Text : "";
		var missing = args.Count > 2 ? args[2].Text : "—";
		var maximum = named.ContainsKey( "maximum" ) ? named["maximum"].Text : "";
		var style = named.ContainsKey( "format" ) ? named["format"].Text : "plain";
		var result = new StringBuilder();
		var last = 0;
		for ( var i = 0; i < 16; i++ )
		{
			var start = text.IndexOf( '{', last );
			if ( start < 0 ) break;
			var end = text.IndexOf( '}', start + 1 );
			if ( end < 0 ) break;
			var field = text.Substring( start + 1, end - start - 1 );
			var value = field == "max" ? maximum : Value( run, field == "value" ? key : field );
			if ( value != "" && field != "max" && (field == "value" ? key : field) != "name" && style != "plain" && SuperuserArgumentParser.IsNumber( value ) )
			{
				var n = SuperuserArgumentParser.ReadNumber( value );
				if ( style == "whole" ) value = SuperuserArgumentParser.Format( Math.Round( n ) );
				if ( style == "decimal" ) value = SuperuserArgumentParser.Format( Math.Round( n * 10 ) / 10 );
				if ( style == "time" && n >= 0 && n <= 1000000000 ) value = SuperuserDuration.Span( (long)n );
				if ( style == "percent" && maximum != "" )
				{
					var limit = SuperuserArgumentParser.ReadNumber( maximum );
					value = limit > 0 ? SuperuserArgumentParser.Format( Math.Round( n * 100 / limit ) ) + "%" : "";
				}
			}
			result.Append( text, last, start - last ).Append( value == "" ? missing : value );
			last = end + 1;
			if ( result.Length >= 4096 ) break;
		}
		if ( result.Length < 4096 ) result.Append( text, last, text.Length - last );
		return SBChatText.Clean( result.ToString(), 4096 );
	}

	public static Dictionary<string, string> Css( string text, SBDesign design, string prefix )
	{
		if ( text.Length > 2048 || prefix.Length > 96 ) throw new Exception( "GUI style exceeds the limit." );
		if ( text.IndexOf( '{' ) < 0 ) return SBGuiCss.Parse( text );
		var result = new StringBuilder();
		var last = 0;
		for ( var i = 0; i < 64; i++ )
		{
			var start = text.IndexOf( '{', last );
			if ( start < 0 ) break;
			var end = text.IndexOf( '}', start + 1 );
			if ( end < 0 ) throw new Exception( "Unclosed style field." );
			var value = design?.Get( prefix + text.Substring( start + 1, end - start - 1 ) ) ?? "";
			if ( value.Length > 256 || value.Contains( ';' ) || value.Contains( ':' ) ) throw new Exception( "Invalid style field." );
			result.Append( text, last, start - last ).Append( value );
			if ( result.Length > 2048 ) throw new Exception( "GUI style exceeds the limit." );
			last = end + 1;
		}
		result.Append( text, last, text.Length - last );
		return SBGuiCss.Parse( result.ToString() );
	}
}
