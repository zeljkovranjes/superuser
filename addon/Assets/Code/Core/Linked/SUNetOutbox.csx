/// <summary>
/// What this server still has to tell the network, kept in one journaled file (superuser/modules/superuser/network.outbox):
/// punishments made here (<see cref="SUNetMade"/>, written in the same journal entry as the ledger record itself, so
/// neither survives a crash without the other), changes of network ranks, and the network punishments lifted on this
/// server only. A lift or edit of an own punishment needs no entry: the ledger and the book's copy differ until the
/// backend confirmed it (<see cref="SUNetBatch"/>).
/// </summary>
public sealed class SUNetOutbox
{
	public const string FileName = "network.outbox";
	/// <summary>Past this many waiting punishments new ones stay on this server.</summary>
	public const int MostMade = 3000;

	List<SUNetMade> _made = new List<SUNetMade>();
	List<SUNetStaffChange> _staff = new List<SUNetStaffChange>();
	HashSet<string> _lifted = new HashSet<string>();
	Dictionary<string, bool> _ranks = new Dictionary<string, bool>();

	public List<SUNetMade> Made => _made;
	public List<SUNetStaffChange> Staff => _staff;
	public bool IsFull => _made.Count >= MostMade;

	public SUNetMade Find( string id )
	{
		foreach ( var made in _made )
			if ( made.Id == id ) return made;
		return null;
	}

	/// <summary>Lifts and edits the backend refused since this server started: never sent again.</summary>
	public HashSet<string> Refused { get; private set; } = new HashSet<string>();

	/// <summary>Whether this network punishment was lifted here, for this server only.</summary>
	public bool Lifted( string id ) => _lifted.Contains( id );
	public void Lift( string id ) => _lifted.Add( id );

	/// <summary>Whether the owner of this server lets a network rank use the rank of the same id here: 1 yes, 0 no, -1 not asked yet.</summary>
	public int RankChoice( string rank ) => !_ranks.ContainsKey( rank ) ? -1 : _ranks[rank] ? 1 : 0;
	public void ChooseRank( string rank, bool use ) => _ranks[rank] = use;

	/// <summary>Forgets lifts of punishments the network no longer has. True when any went.</summary>
	public bool Tidy( SUNetBook book )
	{
		var gone = new List<string>();
		foreach ( var id in _lifted )
			if ( book.ById( id ) is null ) gone.Add( id );
		foreach ( var id in gone ) _lifted.Remove( id );
		return gone.Count > 0;
	}

	public void Remove( string id )
	{
		for ( var i = _made.Count - 1; i >= 0; i-- )
			if ( _made[i].Id == id ) _made.RemoveAt( i );
		for ( var i = _staff.Count - 1; i >= 0; i-- )
			if ( _staff[i].Id == id ) _staff.RemoveAt( i );
	}

	/// <summary>The file's text with <paramref name="more"/> added (null: as it is now).</summary>
	public string Text( SUNetMade more )
	{
		var json = new JsonObject();
		json["v"] = JsonValue.Create( 1 );
		var made = new JsonArray();
		foreach ( var one in _made ) made.Add( Row( one ) );
		if ( more is not null ) made.Add( Row( more ) );
		json["made"] = made;
		var staff = new JsonArray();
		foreach ( var change in _staff )
		{
			var row = new JsonArray();
			row.Add( JsonValue.Create( change.Id ) );
			row.Add( change.Staff.Write() );
			row.Add( JsonValue.Create( change.Actor ) );
			row.Add( JsonValue.Create( change.ActorName ) );
			staff.Add( row );
		}
		json["staff"] = staff;
		json["lifted"] = SuperuserJson.TextArray( _lifted.ToList() );
		var ranks = new JsonObject();
		foreach ( var rank in _ranks.Keys ) ranks[rank] = JsonValue.Create( _ranks[rank] );
		json["ranks"] = ranks;
		return json.ToJsonString();
	}

	static JsonArray Row( SUNetMade made )
	{
		var row = new JsonArray();
		row.Add( JsonValue.Create( made.Id ) );
		row.Add( JsonValue.Create( made.Everywhere ? 1 : 0 ) );
		row.Add( JsonValue.Create( made.Name ) );
		row.Add( JsonValue.Create( made.ActorName ) );
		row.Add( JsonValue.Create( made.Rank ) );
		return row;
	}

	/// <summary>Reads the file; an empty outbox for null or a text that isn't one.</summary>
	public static SUNetOutbox Read( string text )
	{
		var outbox = new SUNetOutbox();
		var json = SuperuserRemoteReply.Parse( text );
		if ( json is null ) return outbox;
		var made = SUNetJson.List( json, "made" );
		if ( made is not null )
			for ( var i = 0; i < made.Count; i++ )
			{
				if ( made[i] is not JsonArray row || row.Count != 5 ) continue;
				outbox._made.Add( new SUNetMade { Id = SUNetJson.TextOf( row[0] ), Everywhere = SUNetJson.LongOf( row[1] ) == 1, Name = SUNetJson.TextOf( row[2] ),
					ActorName = SUNetJson.TextOf( row[3] ), Rank = SUNetJson.TextOf( row[4] ) } );
			}
		var staff = SUNetJson.List( json, "staff" );
		if ( staff is not null )
			for ( var i = 0; i < staff.Count; i++ )
			{
				if ( staff[i] is not JsonArray row || row.Count != 4 ) continue;
				var member = SUNetStaff.Read( row[1] as JsonArray );
				if ( member is not null ) outbox._staff.Add( new SUNetStaffChange { Id = SUNetJson.TextOf( row[0] ), Staff = member, Actor = SUNetJson.TextOf( row[2] ), ActorName = SUNetJson.TextOf( row[3] ) } );
			}
		foreach ( var id in SUNetJson.Texts( SuperuserRemoteReply.Field( json, "lifted" ), 100000 ) ) outbox._lifted.Add( id );
		if ( SuperuserRemoteReply.Field( json, "ranks" ) is JsonObject ranks )
			foreach ( var pair in ranks ) outbox._ranks[pair.Key] = SUNetJson.Flag( ranks, pair.Key );
		return outbox;
	}
}
