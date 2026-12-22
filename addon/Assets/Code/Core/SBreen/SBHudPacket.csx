/// <summary>Closed display protocol. A subject is a live connection id supplied by the host, never by a script.</summary>
public sealed class SBHudPacket
{
	public string Module;
	public string Kind;
	public string Title = "";
	public string Text = "";
	public int Seconds;
	public int Value;
	public Guid Subject;
	public double Until;

	// The label renderer is always literal too. Don't project links, markup or invisible controls into the HUD.
	public static bool Plain( string text, int limit )
	{
		if ( string.IsNullOrWhiteSpace( text ) || text.Length > limit || SBChatText.Clean( text, limit ) != text
			|| text.Contains( "<" ) || text.Contains( ">" ) || text.Contains( ":/" ) || text.Contains( "\\" ) || text.Contains( "@" ) ) return false;
		var lower = text.ToLowerInvariant();
		if ( lower.Contains( "www." ) || lower.Contains( "javascript:" ) || lower.Contains( "data:" ) || lower.Contains( "mailto:" ) ) return false;
		for ( int i = 1; i + 1 < text.Length; i++ )
			if ( text[i] == '.' && char.IsLetterOrDigit( text[i - 1] ) && char.IsLetter( text[i + 1] ) ) return false;
		return true;
	}

	public bool Valid()
	{
		if ( !SBParser.IsId( Module ) || (Kind == "badge") != (Subject != Guid.Empty) ) return false;
		if ( Kind == "banner" ) return Seconds >= 1 && Seconds <= 120 && Value >= -1 && Value <= 100 && Plain( Title, 48 ) && Plain( Text, 240 );
		if ( Title != "" ) return false;
		if ( Kind == "notify" ) return Seconds >= 1 && Seconds <= 15 && Value == 0 && Plain( Text, 120 );
		if ( Kind == "badge" ) return Seconds >= 1 && Seconds <= 120 && Value == 0 && Plain( Text, 24 );
		if ( Text != "" || Seconds != 0 ) return false;
		if ( Kind == "meters" ) return Value >= 0 && Value <= 7;
		if ( Kind == "names" ) return Value == 0 || Value == 1;
		return (Kind == "clear" || Kind == "clearTags") && Value == 0;
	}

	static int Number( SBValue value )
	{
		if ( value.Kind != "int" || !SuperuserArgumentParser.IsInteger( value.Text ) ) return -2;
		var number = SuperuserArgumentParser.ReadInteger( value.Text );
		return number < 0 || number > 2147483647 ? -2 : (int)number;
	}

	static int Flag( SBValue value, int bit )
	{
		if ( value.Kind != "bool" || (value.Text != "true" && value.Text != "false") ) return -1;
		return value.Text == "true" ? bit : 0;
	}

	public static SBHudPacket Project( string module, string name, List<SBValue> args, Guid subject )
	{
		var packet = new SBHudPacket { Module = module, Subject = subject };
		if ( name == "hud.banner" || name == "hud.announce" )
		{
			var i = name == "hud.banner" ? 1 : 0;
			if ( !SBChecker.Text( args[i].Kind ) || !SBChecker.Text( args[i + 1].Kind ) ) return null;
			packet.Kind = "banner";
			packet.Title = args[i].Text;
			packet.Text = args[i + 1].Text;
			packet.Seconds = Number( args[i + 2] );
			packet.Value = args.Count > i + 3 ? Number( args[i + 3] ) : -1;
			if ( args.Count > i + 3 && packet.Value < 0 ) return null;
		}
		else if ( name == "hud.notify" || name == "hud.badge" )
		{
			if ( !SBChecker.Text( args[1].Kind ) ) return null;
			packet.Kind = name == "hud.notify" ? "notify" : "badge";
			packet.Text = args[1].Text;
			packet.Seconds = Number( args[2] );
		}
		else if ( name == "hud.meters" )
		{
			packet.Kind = "meters";
			packet.Value = Flag( args[1], 1 ) | Flag( args[2], 2 ) | Flag( args[3], 4 );
		}
		else if ( name == "hud.names" )
		{
			packet.Kind = "names";
			packet.Value = Flag( args[1], 1 );
		}
		else if ( name == "hud.clear" ) packet.Kind = "clear";
		else return null;
		return packet.Valid() ? packet : null;
	}

	// The ordinary command grant alone never authorizes changing another player's display.
	public static bool MayTarget( SuperuserRankResolver resolver, string actor, string target ) =>
		SuperuserSteamId.IsValid( actor ) && SuperuserSteamId.IsValid( target ) && resolver.Immunity( actor ) > resolver.Immunity( target )
		&& resolver.MayAct( actor, SuperuserPermissions.ModulesManage, target ).IsAllowed;
}
