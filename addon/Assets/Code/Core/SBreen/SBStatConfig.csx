/// <summary>Only bounded display data, not callbacks, settings or runtime types, enters a stat editor.</summary>
public sealed class SBStatConfig
{
	public string Catalog;
	public string Command;
	public string Perm;
	public string Noun;
	public string Give;
	public double MinPercent;
	public double MaxPercent;
	public List<string> Profiles = new List<string>();
	public Dictionary<string, string> Groups = new Dictionary<string, string>();
	public Dictionary<string, string> Metrics = new Dictionary<string, string>();
	public Dictionary<string, string> Bulk = new Dictionary<string, string>();

	public static bool Profile( string name )
	{
		if ( string.IsNullOrEmpty( name ) || name.Length > 32 || name.Trim() != name ) return false;
		foreach ( var c in name ) if ( "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 _-".IndexOf( c ) < 0 ) return false;
		return true;
	}

	static bool Label( string text ) => !string.IsNullOrWhiteSpace( text ) && SBChatText.Clean( text, 48 ) == text;

	static bool Formula( string expression )
	{
		var terms = expression.Split( ' ' );
		if ( terms.Length > 64 ) return false;
		var depth = 0;
		foreach ( var term in terms )
		{
			if ( term == "ceil" ) { if ( depth == 0 ) return false; continue; }
			if ( term == "+" || term == "-" || term == "*" || term == "/" || term == "min" || term == "max" || term == "or" )
			{
				if ( depth < 2 ) return false;
				depth--;
				continue;
			}
			depth++;
			if ( SuperuserArgumentParser.IsNumber( term ) ) continue;
			var parts = term.Split( ':' );
			if ( parts.Length > 2 || !SuperuserKey.IsValid( parts[0] ) || parts.Length == 2 && !SuperuserArgumentParser.IsNumber( parts[1] ) ) return false;
		}
		return depth == 1;
	}

	static void Rows( Dictionary<string, string> target, string text, bool metrics )
	{
		foreach ( var row in text.Split( ';' ) )
		{
			var cells = row.Split( ',' );
			var label = cells[0];
			if ( cells.Length < 2 || !Label( label ) || target.Count >= 16 || target.ContainsKey( label ) )
				throw new Exception( "Use up to 16 uniquely labeled stat rows." );
			var value = row.Substring( label.Length + 1 );
			if ( metrics )
			{
				if ( cells.Length != 2 || !Formula( value ) ) throw new Exception( "Expected a bounded postfix formula for " + label + "." );
			}
			else
			{
				var keys = new HashSet<string>();
				for ( int i = 1; i < cells.Length; i++ )
					if ( !SuperuserKey.IsValid( cells[i] ) || !keys.Add( cells[i] ) || keys.Count > 32 || value.Length > SuperuserTokenizer.MaximumTokenLength )
						throw new Exception( "Expected up to 32 unique stat keys per row, 512 characters in total." );
			}
			target.Add( label, value );
		}
	}

	public static SBStatConfig Read( SBViewWire view )
	{
		var result = new SBStatConfig();
		result.Catalog = view.Arg( "catalog", 0, "" );
		result.Command = view.Module + "." + view.Arg( "command", 1, "" );
		result.Perm = view.Arg( "perm", -1, "" );
		result.Noun = view.Arg( "noun", 2, "" );
		result.Give = view.Arg( "give", 3, "" );
		if ( result.Catalog != "weapons" || !SuperuserKey.IsValid( result.Perm ) || !result.Perm.StartsWith( view.Module + "." )
			|| !Label( result.Noun ) || !Label( result.Give ) ) throw new Exception( "Use a supported catalog, local perm: and short labels." );
		var seen = new HashSet<string>();
		foreach ( var profile in view.Arg( "profiles", 4, "" ).Split( ',' ) )
		{
			if ( !Profile( profile ) || !seen.Add( profile.ToLowerInvariant() ) || seen.Count > 16 ) throw new Exception( "Use 1 to 16 unique profile names of up to 32 characters." );
			result.Profiles.Add( profile );
		}
		Rows( result.Groups, view.Arg( "groups", 5, "" ), false );
		Rows( result.Metrics, view.Arg( "metrics", 6, "" ), true );
		Rows( result.Bulk, view.Arg( "bulk", 7, "" ), false );
		var low = view.Arg( "minPercent", 8, "" );
		var high = view.Arg( "maxPercent", 9, "" );
		if ( !SuperuserArgumentParser.IsNumber( low ) || !SuperuserArgumentParser.IsNumber( high ) ) throw new Exception( "Supply numeric percentage bounds." );
		result.MinPercent = SuperuserArgumentParser.ReadNumber( low );
		result.MaxPercent = SuperuserArgumentParser.ReadNumber( high );
		if ( result.MinPercent < -100 || result.MinPercent > 0 || result.MaxPercent < 0 || result.MaxPercent > 1000 ) throw new Exception( "Use a percentage range between -100 and 1000 containing zero." );
		return result;
	}
}
