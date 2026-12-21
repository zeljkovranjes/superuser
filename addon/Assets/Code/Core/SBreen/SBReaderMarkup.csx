/// <summary>Native document typography only. No engine selectors, layout, external resources or executable markup.</summary>
public sealed class SBReaderMarkup
{
	public Dictionary<string, Dictionary<string, string>> Styles;
	readonly List<string> _tags = new List<string>();

	public static string Problem( string html ) => SBHtmlDocument.Local( html, new SBReaderMarkup() ).Error;

	public string Tag( string tag, bool closing, bool single )
	{
		if ( tag.StartsWith( "!" ) || tag == "br" || tag == "hr" || tag == "meta" ) return "";
		if ( tag == "script" || tag == "iframe" || tag == "object" || tag == "form" || tag == "link" || tag == "img" || tag == "svg" )
			return "Only local text, HTTPS links and typography are supported.";
		if ( tag == "" ) return "Enter a valid HTML tag.";
		if ( closing )
		{
			if ( _tags.Count == 0 || _tags[_tags.Count - 1] != tag ) return "Unexpected closing tag: " + tag + ".";
			_tags.RemoveAt( _tags.Count - 1 );
		}
		else if ( !single )
		{
			if ( _tags.Count >= 16 ) return "Use at most 16 nested elements.";
			_tags.Add( tag );
		}
		return "";
	}

	public string Finish() => _tags.Count == 0 ? "" : "Missing closing tag: " + _tags[_tags.Count - 1] + ".";

	public string Parse( string css )
	{
		var at = 0;
		while ( at < css.Length )
		{
			while ( at < css.Length && char.IsWhiteSpace( css[at] ) ) at++;
			if ( at == css.Length ) break;
			var start = css.IndexOf( '{', at );
			var end = css.IndexOf( '}', at );
			if ( start < at || end <= start ) return "Expected selector { property: value; }.";
			var selector = css.Substring( at, start - at ).Trim().ToLowerInvariant();
			if ( selector != "body" && selector != "p" && selector != "div" && selector != "pre" && selector != "li" && selector != "blockquote"
				&& selector != "a" && selector != "code" && !(selector.Length == 2 && selector[0] == 'h' && selector[1] >= '1' && selector[1] <= '6') )
				return "Use a single body, heading, p, div, pre, li, blockquote, a or code selector.";
			Styles ??= new Dictionary<string, Dictionary<string, string>>();
			if ( !Styles.ContainsKey( selector ) ) Styles[selector] = new Dictionary<string, string>();
			foreach ( var part in css.Substring( start + 1, end - start - 1 ).Split( ';' ) )
			{
				if ( string.IsNullOrWhiteSpace( part ) ) continue;
				var colon = part.IndexOf( ':' );
				if ( colon < 1 ) return "Expected a CSS property: value pair.";
				var name = part.Substring( 0, colon ).Trim().ToLowerInvariant();
				var value = part.Substring( colon + 1 ).Trim();
				if ( name == "font-style" )
				{
					if ( value != "italic" && value != "normal" ) return "Use italic or normal.";
				}
				else
				{
					if ( name != "color" && name != "background-color" && name != "font-size" && name != "font-weight" && name != "text-align" )
						return "Supported CSS: color, background-color, font-size, font-weight, font-style and text-align.";
					var error = SBMarkupCss.Problem( name, value );
					if ( error != "" ) return error;
				}
				Styles[selector][name] = value;
			}
			at = end + 1;
		}
		return "";
	}
}
