/// <summary>One module's host-side state. Pending changes hold names, never pre-authorized data.</summary>
public sealed class SBSyncFeed
{
	public SBDataSchema Schema;
	public SBDataBook Players;
	public SBDataBook Server;
	public Dictionary<string, SBSyncView> Views = new Dictionary<string, SBSyncView>();
	public Dictionary<string, SBValue> Shared = new Dictionary<string, SBValue>();
	public Dictionary<string, Dictionary<string, SBValue>> Personal = new Dictionary<string, Dictionary<string, SBValue>>();
	public HashSet<string> Permissions = new HashSet<string>();
	public Dictionary<string, Guid> Tickets { get; private set; } = new Dictionary<string, Guid>();
	public bool Active;

	public SBSyncFeed( SBDataSchema schema )
	{
		Schema = schema;
		Observe( schema.Player );
		Observe( schema.Server );
	}

	void Observe( Dictionary<string, SBDataField> fields )
	{
		foreach ( var field in fields.Values )
		{
			if ( string.IsNullOrEmpty( field.Audience ) || field.Audience == "none" ) continue;
			Active = true;
			if ( field.Audience.StartsWith( "perm:" ) ) Permissions.Add( field.Audience.Substring( 5 ) );
		}
	}

	public void Changed( string id, string name )
	{
		if ( !Schema.Visible( id == "" ? "server" : "player", name ) ) return;
		var key = id + "/" + name;
		foreach ( var view in Views.Values ) view.Enqueue( key );
	}

	// A join handler can call setFor before Tick sees the new connection. Rebind first, so the
	// previous ticket's private state is never mixed with (or cleared over) the new join's values.
	public void Connect( string id, Guid ticket )
	{
		if ( Tickets.ContainsKey( id ) )
		{
			if ( Tickets[id] == ticket ) return;
			Disconnect( id );
		}
		Tickets[id] = ticket;
	}

	public void Disconnect( string id )
	{
		Views.Remove( id );
		Personal.Remove( id );
		Tickets.Remove( id );
	}

	public SBValue Set( string call, List<SBValue> args )
	{
		var one = call == "sync.setFor";
		if ( !one && call != "sync.set" ) throw new Exception( "Client sync reads are unavailable on the host." );
		var id = one ? SBDataValue.Handle( args[0] ) : "";
		var name = args[one ? 1 : 0].Text;
		var input = args[one ? 2 : 1];
		if ( name.Length > 32 || !SuperuserKey.IsValid( name ) || Schema.Player.ContainsKey( name ) || Schema.Server.ContainsKey( name ) )
			throw new Exception( "Use a distinct transient key of 1–32 characters." );
		if ( input.Text.Length > SBDataField.MaximumText ) return SBDataValue.Bool( false );
		var value = SBDataField.Scalar( input.Kind, input );
		var target = Shared;
		if ( one )
		{
			if ( !Personal.ContainsKey( id ) )
			{
				if ( Personal.Count >= SBSyncView.MaximumPlayers ) return SBDataValue.Bool( false );
				Personal[id] = new Dictionary<string, SBValue>();
			}
			target = Personal[id];
		}
		if ( !target.ContainsKey( name ) && target.Count >= 64 ) return SBDataValue.Bool( false );
		target[name] = value;
		Active = true;
		if ( !one ) foreach ( var fields in Personal.Values ) fields.Remove( name );
		foreach ( var viewer in Views.Keys )
			if ( !one || viewer == id ) Views[viewer].Enqueue( "~/" + name );
		return SBDataValue.Bool( true );
	}

	public SBValue Transient( string id, string name )
	{
		if ( Personal.ContainsKey( id ) && Personal[id].ContainsKey( name ) ) return Personal[id][name];
		return Shared.ContainsKey( name ) ? Shared[name] : null;
	}
}
