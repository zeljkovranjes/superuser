/// <summary>A flat, bounded copy of game readouts. No player lookup accepts a script-supplied string.</summary>
public sealed class SBGuiReadout : SBHost
{
	public int Health, Armor, Ammo, Clip, Reserve, Ping, Width, Height;
	public string Weapon = "", Position = "", LookingAt = "";
	public double Speed, Time, Fps;
	public List<SBGuiPlayer> Players = new List<SBGuiPlayer>();
	public int Count;
	public SBPublicCache Public;

	public override int Withdrawal => Public is null ? 0 : Public.Withdrawal;
	public override SBPublicCell Cell( string steamId, string key )
	{
		if ( Public is null ) return null;
		for ( int i = 0; i < Count; i++ )
			if ( Players[i].Id == steamId && Players[i].Ticket is not null ) return Public.Bind( Players[i].Ticket, key );
		return null;
	}

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		switch ( name )
		{
			case "local.health": return SBDataValue.Int( Health );
			case "local.armor": return SBDataValue.Int( Armor );
			case "local.ammo": return SBDataValue.Int( Ammo );
			case "local.clip": return SBDataValue.Int( Clip );
			case "local.reserve": return SBDataValue.Int( Reserve );
			case "local.weapon": return SBDataValue.Text( Weapon );
			case "local.speed": return SBDataValue.Number( Speed );
			case "local.position": return SBDataValue.Text( Position );
			case "local.lookingAt": return SBDataValue.Text( LookingAt );
			case "local.time": return SBDataValue.Number( Time );
			case "local.fps": return SBDataValue.Number( Fps );
			case "local.screenWidth": return SBDataValue.Int( Width );
			case "local.screenHeight": return SBDataValue.Int( Height );
			case "local.players": return SBDataValue.Int( Count );
			case "local.at":
				var at = SuperuserArgumentParser.ReadInteger( args[0].Text );
				if ( at < 0 || at >= Count ) throw new Exception( "Player outside the visible roster." );
				return new SBValue( "player", Players[(int)at].Id );
		}
		if ( name == "local.ping" && args.Count == 0 ) return SBDataValue.Int( Ping );
		var id = SBDataValue.Handle( args[0] );
		if ( name == "local.id" ) return SBDataValue.Text( id );
		if ( name == "local.value" ) return SBDataValue.Text( Value( id, args[1].Text ) );
		SBGuiPlayer row = null;
		for ( int i = 0; i < Count; i++ ) if ( Players[i].Id == id ) { row = Players[i]; break; }
		switch ( name )
		{
			case "local.name": return SBDataValue.Text( row is null ? "" : row.Name );
			case "local.rank": return SBDataValue.Text( row is null ? "" : row.Rank );
			case "local.team": return SBDataValue.Text( row is null ? "" : row.Team );
			case "local.kills": return SBDataValue.Int( row is null ? -1 : row.Kills );
			case "local.deaths": return SBDataValue.Int( row is null ? -1 : row.Deaths );
			case "local.ping": return SBDataValue.Int( row is null ? 0 : row.Ping );
		}
		throw new Exception( "Unknown GUI readout." );
	}
}
