/// <summary>One ballot and its optional staff review. Poll text and player names are never command arguments.</summary>
public sealed class SuperuserVotesBallot
{
	public const int ReviewSeconds = 60;
	public const int MaximumLength = 160;

	public string Kind { get; private set; }
	public string Target { get; private set; } = "";
	public string Question { get; private set; }
	public bool Moderation => Kind == "kick" || Kind == "ban" || Kind == "mute";
	public bool NeedsLength => Kind == "ban" || Kind == "mute";
	public int Yes { get; private set; }
	public int No { get; private set; }
	public float Ends { get; private set; }
	public bool Reviewing { get; private set; }
	public bool Passed => Yes > 0 && Yes / (double)(Yes + No) >= _ratio;

	double _ratio;
	bool _approved;
	long _seconds;
	HashSet<string> _voted = new HashSet<string>();

	SuperuserVotesBallot( string kind, string text )
	{
		Kind = kind;
		if ( kind != "poll" ) Target = text;
		Question = kind == "poll" ? "Poll: " + text : kind + " " + text;
	}

	/// <summary>After handling yes/no. Explicit forms take precedence; a bare package ident is also a map vote.</summary>
	public static SuperuserVotesBallot Parse( string choice )
	{
		var text = (choice ?? "").Trim();
		if ( text == "" || text.Length > MaximumLength ) return null;
		var space = text.IndexOf( ' ' );
		var kind = (space < 0 ? text : text.Substring( 0, space )).ToLowerInvariant();
		if ( space < 0 && SuperuserMapsLists.IsIdent( kind ) ) return new SuperuserVotesBallot( "map", kind );
		if ( kind != "map" && kind != "poll" && kind != "kick" && kind != "ban" && kind != "mute" )
			return new SuperuserVotesBallot( "poll", text );
		if ( space < 0 ) return null;
		var value = text.Substring( space + 1 ).Trim();
		if ( value == "" ) return null;
		if ( kind == "map" )
		{
			value = value.ToLowerInvariant();
			if ( !SuperuserMapsLists.IsIdent( value ) ) return null;
		}
		return new SuperuserVotesBallot( kind, value );
	}

	/// <summary>Resolve once before opening. Use the ordinary command parser's ambiguity and online checks.</summary>
	public string Resolve( List<SuperuserPlayerCandidate> players )
	{
		var command = new SuperuserCommandDescriptor( "vote", SuperuserVotesCommands.Open, "Start a moderation vote.", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Player( "target", "An online player.", SuperuserTargetPolicy.OnlinePlayer ) );
		var parsed = SuperuserArgumentParser.Parse( command, new List<string> { Target }, players );
		if ( !parsed.IsSuccess ) return parsed.Error;
		Target = parsed.Arguments.Player( "target" );
		var player = players.First( candidate => candidate.SteamId == Target );
		Question = $"{Kind} {SuperuserAuditEntry.Brief( player.DisplayName, 48 )} ({Target})";
		return null;
	}

	public void Open( float now, int seconds, double ratio )
	{
		Ends = now + seconds;
		_ratio = ratio;
	}

	public bool Cast( string id, bool yes, float now )
	{
		if ( Reviewing || now >= Ends || !SuperuserSteamId.IsValid( id ) || !_voted.Add( id ) ) return false;
		if ( yes ) Yes++;
		else No++;
		return true;
	}

	public void Review( float now )
	{
		if ( Reviewing || now < Ends || !Passed || Kind == "poll" ) return;
		Reviewing = true;
		Ends = now + ReviewSeconds;
	}

	/// <summary>Only an explicit match approves a passed request. Duration: -1 omitted, 0 permanent, else seconds.</summary>
	public bool Approve( float now, string action, string target, long seconds )
	{
		if ( !Reviewing || _approved || now >= Ends || action != Kind || target != Target || (seconds >= 0) != NeedsLength ) return false;
		_approved = true;
		_seconds = seconds;
		return true;
	}

	/// <summary>Use only the bound Steam ID, an allow-listed command and a staff-selected, parsed duration.</summary>
	public string ModerationLine()
	{
		if ( !_approved || !Moderation || !SuperuserSteamId.IsValid( Target ) ) return null;
		var command = Kind == "mute" ? "gag" : Kind;
		var length = !NeedsLength ? "" : _seconds == 0 ? " perm" : " " + SuperuserDuration.OfSeconds( _seconds ).Text();
		return $"{command} {Target}{length} Staff-confirmed vote ({Yes} yes, {No} no)";
	}
}
