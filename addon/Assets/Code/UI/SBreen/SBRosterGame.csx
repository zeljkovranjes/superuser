/// <summary>Game adapter for ui.scoreboard. An unrecognized game can still render the public connection
/// list; unavailable scores stay unavailable rather than showing made-up values.</summary>
public class SBRosterGame
{
	public SBRosterLive Surface;
	public bool Adapting;
	public int Kills;
	public int Deaths;
	public bool Dead;
	public string Team;

	public virtual bool Busy( Scene scene ) => false;
	public virtual bool LightTheme( Scene scene ) => true;
	public virtual bool FriendOfLocalPlayer( Connection connection ) => false;
	public virtual Sandbox.UI.Panel NativeBoard( Scene scene ) => null;
	public virtual void Collect( Scene scene ) { }

	public virtual void Read( SuperuserHost host, Connection connection )
	{
		Kills = -1;
		Deaths = -1;
		Dead = false;
		var adapter = host.Adapter;
		Team = TeamName( adapter is null ? null : adapter.Body( connection ) );
	}

	// Other games may have hidden teams and confidential health. Only an actual integration can opt in.
	static readonly string[] Empty = new string[0];
	public virtual string[] PublicKeys() => Empty;
	public virtual string BuddyVersion( Scene scene ) => null;
	public virtual SuperuserPropProtectionBuddies Buddies() => null;
	public virtual void PublicRead( SuperuserHost host, Connection connection, GameObject body, SBPublicRow row, SBPublicKeys keys ) { }

	public static string TeamName( GameObject body )
	{
		var name = PublicTeam( body );
		return name != "" ? name : SuperuserLocale.Text( "Players" );
	}

	public static string PublicTeam( GameObject body )
	{
		if ( body is not null && body.IsValid() )
		{
			foreach ( var tag in body.Tags.TryGetAll() )
				if ( tag.Length > 5 && tag.StartsWith( "team_" ) ) return SBChatText.Clean( tag.Substring( 5 ), 48 );
		}
		return "";
	}
}
