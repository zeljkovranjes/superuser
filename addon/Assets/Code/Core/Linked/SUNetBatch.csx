/// <summary>
/// The changes this server owes the network, worked out from the ledger, the outbox and the book: new punishments, lifts and
/// edits of its own ones, staff changes and the ranks' network permissions. As many as fit into one upload go together.
/// Every change has an id made here (a lift's comes from its record), so sending one twice changes nothing.
/// Changes are lists of values (services/network/src/pack.ts) to fit more of them into a request.
/// </summary>
public sealed class SUNetBatch
{
	public const int MostChanges = 200;

	public JsonArray Changes { get; private set; } = new JsonArray();
	/// <summary>The outbox entries in it.</summary>
	public List<string> Ids { get; private set; } = new List<string>();

	public static SUNetBatch Build( SUNetOutbox outbox, SUNetBook book, SuperuserModerationLedger ledger, string here, Dictionary<string, List<string>> grants )
	{
		var batch = new SUNetBatch();
		foreach ( var made in outbox.Made )
		{
			if ( batch.Changes.Count >= MostChanges - 1 ) return batch;
			batch.Ids.Add( made.Id );
			var record = ledger.ById( made.Id );
			if ( record is null ) continue;
			batch.Punish( made, record );
			if ( record.IsRevoked ) batch.Revoke( record );
		}
		foreach ( var row in book.All() )
		{
			if ( row.Origin != here || outbox.Find( row.Id ) is not null ) continue;
			var record = ledger.ById( row.Id );
			if ( record is null ) continue;
			if ( batch.Changes.Count >= MostChanges ) return batch;
			if ( record.IsRevoked )
			{
				if ( !outbox.Refused.Contains( record.Id + "-d" ) ) batch.Revoke( record );
			}
			else if ( record.EditCount > 0 && !outbox.Refused.Contains( LastEdit( record ).Id ) && (record.Reason != row.Reason || record.Expires != row.Expires) ) batch.Amend( record );
		}
		foreach ( var change in outbox.Staff )
		{
			if ( batch.Changes.Count >= MostChanges ) return batch;
			batch.Ids.Add( change.Id );
			batch.Staff( change );
		}
		if ( grants is not null && book.Rules.Main == here && !book.Rules.Same( grants ) ) batch.Ranks( grants );
		return batch;
	}

	void Punish( SUNetMade made, SuperuserModerationRecord record )
	{
		var row = Row( "p", record.Id );
		row.Add( JsonValue.Create( SuperuserModerationFormat.KindName( record.Kind ) ) );
		row.Add( JsonValue.Create( record.Target ) );
		row.Add( JsonValue.Create( made.Name ) );
		row.Add( JsonValue.Create( record.Reason ) );
		row.Add( JsonValue.Create( record.Expires * 1000 ) );
		row.Add( JsonValue.Create( record.Created * 1000 ) );
		row.Add( JsonValue.Create( record.Actor ) );
		row.Add( JsonValue.Create( made.ActorName ) );
		row.Add( JsonValue.Create( made.Rank ) );
		row.Add( JsonValue.Create( record.Points ) );
		row.Add( JsonValue.Create( made.Everywhere ? 1 : 0 ) );
		Changes.Add( row );
	}

	void Revoke( SuperuserModerationRecord record )
	{
		var row = Row( "r", record.Id + "-d" );
		row.Add( JsonValue.Create( record.Id ) );
		row.Add( JsonValue.Create( record.RevokeReason ) );
		row.Add( JsonValue.Create( record.RevokedBy ) );
		row.Add( JsonValue.Create( "" ) );
		Changes.Add( row );
	}

	void Amend( SuperuserModerationRecord record )
	{
		var last = LastEdit( record );
		var row = Row( "a", last.Id );
		row.Add( JsonValue.Create( record.Id ) );
		row.Add( JsonValue.Create( record.Reason ) );
		row.Add( JsonValue.Create( record.Expires * 1000 ) );
		row.Add( JsonValue.Create( last.Actor ) );
		row.Add( JsonValue.Create( "" ) );
		Changes.Add( row );
	}

	static SuperuserModerationEdit LastEdit( SuperuserModerationRecord record )
	{
		var edits = record.Edits();
		return edits[edits.Count - 1];
	}

	void Staff( SUNetStaffChange change )
	{
		var staff = change.Staff;
		var row = Row( "s", change.Id );
		row.Add( JsonValue.Create( staff.SteamId ) );
		row.Add( JsonValue.Create( staff.Name ) );
		row.Add( JsonValue.Create( staff.Rank ) );
		row.Add( JsonValue.Create( staff.Scoped ? "scoped" : "global" ) );
		row.Add( SuperuserJson.TextArray( staff.Servers ) );
		row.Add( JsonValue.Create( change.Actor ) );
		row.Add( JsonValue.Create( change.ActorName ) );
		Changes.Add( row );
	}

	void Ranks( Dictionary<string, List<string>> grants )
	{
		var permissions = new JsonObject();
		foreach ( var rank in grants.Keys ) permissions[rank] = SuperuserJson.TextArray( grants[rank] );
		var row = Row( "k", Guid.NewGuid().ToString() );
		row.Add( permissions );
		row.Add( JsonValue.Create( SuperuserRankResolver.Console ) );
		row.Add( JsonValue.Create( "" ) );
		Changes.Add( row );
	}

	static JsonArray Row( string op, string id )
	{
		var row = new JsonArray();
		row.Add( JsonValue.Create( op ) );
		row.Add( JsonValue.Create( id ) );
		return row;
	}
}
