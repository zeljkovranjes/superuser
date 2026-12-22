/// <summary>Live, permission-filtered tags. Player identity is connection-bound, prop identity is an observed object plus its claim.</summary>
public sealed class SBTagHost
{
	List<SBTagLease> _live = new List<SBTagLease>();
	Dictionary<SBInstance, SBWindowLimit> _writes = new Dictionary<SBInstance, SBWindowLimit>();
	SBWindowLimit _total = new SBWindowLimit( 64, 1 );

	static bool Allowed( SuperuserHostState state ) => SBOverrides.Allowed( state, "nametags" ) && SBOverrides.Allowed( state, "hud" );

	public static SBValue Call( SBInstance script, string name, List<SBValue> args )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( !SuperuserHost.IsHostMachine() || host is null || host.State != script.State || script.State.IsMigrated || !script.Enabled( script.Gate )
			|| !Allowed( script.State ) || !script.State.Modules.Scripts.Active.Contains( script ) || !SBParser.IsId( args[0].Text ) ) return SBDataValue.Bool( false );
		var hub = SBHub.Ensure( host );
		return SBDataValue.Bool( hub.Menus.Tags.Change( hub, host, script, name, args ) );
	}

	bool Change( SBHub hub, SuperuserHost host, SBInstance script, string name, List<SBValue> args )
	{
		var now = RealTime.NowDouble;
		if ( !_writes.ContainsKey( script ) ) _writes[script] = new SBWindowLimit( 32, 1 );
		if ( !_writes[script].Allow( now ) || !_total.Allow( now ) ) return false;
		var existing = -1;
		var count = 0;
		for ( int i = 0; i < _live.Count; i++ )
		{
			var lease = _live[i];
			if ( lease.Script != script ) continue;
			count++;
			if ( lease.Spec.Id == args[0].Text ) existing = i;
		}
		if ( name == "tag.remove" )
		{
			if ( existing < 0 ) return false;
			Drop( hub, existing );
			return true;
		}
		if ( existing < 0 && (count >= 32 || _live.Count >= 96) ) return false;
		var adapter = host.Adapter;
		GameObject prop = null;
		Connection owner = null;
		if ( name == "tag.prop" )
		{
			if ( !adapter.IsValid() ) return false;
			prop = adapter.ScriptTagProp( script, args[2].Text );
			if ( !prop.IsValid() || prop.IsDestroyed || prop.Scene != host.Scene || !prop.Network.Active ) return false;
			owner = adapter.ScriptOwner( prop );
		}
		else if ( name == "tag.player" ) owner = SBMotion.Resolve( script, args[2] );
		var subject = name == "tag.world" ? "" : SBMotion.Visible( script, owner );
		if ( subject is null ) return false;
		var tag = SBTagSpec.Project( script.Program, name, args, subject );
		if ( tag is null ) return false;
		if ( existing >= 0 ) Drop( hub, existing );
		var added = new SBTagLease { Script = script, Gate = script.Gate, Spec = tag, Owner = owner, Prop = prop, Until = now + tag.Seconds };
		_live.Add( added );
		// Frame delivers only surviving leases after the transaction. A rejected lease has no recipients.
		if ( !script.Starting ) added.Deliver( hub, script.State.Players() );
		return true;
	}

	void Drop( SBHub hub, int index )
	{
		var lease = _live[index];
		_live.RemoveAt( index );
		foreach ( var id in lease.Recipients )
		{
			var player = Connection.Find( id );
			if ( player is not null ) SBMenuService.Send( hub, player, lease.Script.Program.Id, "-" + lease.Spec.Id, null );
		}
	}

	public void Frame( SBHub hub, SuperuserHost host )
	{
		if ( _live.Count == 0 ) return;
		var enabled = Allowed( host.State );
		var audience = host.State.Players();
		for ( int i = _live.Count - 1; i >= 0; i-- )
		{
			var lease = _live[i];
			if ( !enabled || !lease.Valid( host ) ) Drop( hub, i );
			else lease.Deliver( hub, audience );
		}
	}

	public void Forget( SBHub hub, SBInstance script )
	{
		_writes.Remove( script );
		for ( int i = _live.Count - 1; i >= 0; i-- ) if ( _live[i].Script == script ) Drop( hub, i );
	}

	public void Disconnect( Connection player )
	{
		foreach ( var lease in _live ) lease.Recipients.Remove( player.Id );
	}
}
