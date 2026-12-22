/// <summary>Each module's client cache. Transient keys are GUI events, never stored-field reads.</summary>
public sealed class SBSyncCache
{
	Dictionary<string, SBValue> _values = new Dictionary<string, SBValue>();

	public string Read( string subject, string name )
	{
		var key = subject + "/" + name;
		return subject != "~" && _values.ContainsKey( key ) ? _values[key].Text : "";
	}

	public SBValue Call( SBProgram program, string name, List<SBValue> args, string viewer )
	{
		var scope = name == "sync.server" ? "server" : "player";
		var subject = scope == "server" ? "" : name == "sync.of" ? SBDataValue.Handle( args[0] ) : viewer;
		var field = args[name == "sync.of" ? 1 : 0].Text;
		if ( !program.Data.Visible( scope, field ) ) throw new Exception( "Not a replicated field." );
		var key = subject + "/" + field;
		var kind = program.Data.Field( scope, field ).Kind;
		if ( scope == "player" && !SuperuserSteamId.IsValid( subject ) ) return SBDataField.Zero( kind );
		return _values.ContainsKey( key ) && _values[key].Kind == kind ? _values[key] : SBDataField.Zero( kind );
	}

	public List<string> Apply( string packet )
	{
		if ( packet.Length > SBSyncView.PacketSize ) throw new Exception( "Sync packet too large." );
		var rows = JsonNode.Parse( packet ) as JsonArray;
		if ( rows is null || rows.Count > 64 ) throw new Exception( "Invalid sync packet." );
		var changes = new List<string>( rows.Count * 2 );
		for ( var i = 0; i < rows.Count; i++ )
		{
			var row = rows[i] as JsonArray;
			if ( row is null || row.Count != 3 ) throw new Exception( "Invalid sync row." );
			var key = row[0].GetValue<string>();
			var kind = row[1].GetValue<string>();
			var text = row[2].GetValue<string>();
			var split = key.IndexOf( '/' );
			if ( split < 0 ) throw new Exception( "Invalid sync key." );
			var subject = key.Substring( 0, split );
			var name = key.Substring( split + 1 );
			if ( subject != "" && subject != "~" && !SuperuserSteamId.IsValid( subject ) || name.Length > 32 || !SuperuserKey.IsValid( name ) )
				throw new Exception( "Invalid sync key." );
			if ( kind == "" ) _values.Remove( key );
			else if ( subject != "~" )
			{
				if ( !_values.ContainsKey( key ) && _values.Count >= (SBSyncView.MaximumPlayers + 1) * 32 ) throw new Exception( "Sync cache full." );
				_values[key] = SBDataField.Scalar( kind, new SBValue( kind, text ) );
			}
			changes.Add( name );
			changes.Add( text );
		}
		return changes;
	}
}
