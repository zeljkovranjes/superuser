/// <summary>Exports belong to the producing script, even if it has no GUI. Subscriptions belong to a viewer's GUI lease.</summary>
public sealed class SBPublicValues
{
	public SBPublicStore Store;
	readonly Dictionary<Guid, SBPublicViewer> _views = new Dictionary<Guid, SBPublicViewer>();
	public readonly List<SBPublicChannel> Groups = new List<SBPublicChannel>();
	public SBInstance Script;
	public SBPublicDemand Demand;
	SBPublicDemand _next;
	Guid _hub;
	int _stamp;

	public static SBValue Call( SBInstance script, string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( !SuperuserHost.IsHostMachine() || !script.Enabled( "" ) || !script.Program.Enabled ) return SBDataValue.Bool( false );
		var self = script.Public ??= new SBPublicValues();
		var store = self.Store ??= new SBPublicStore( script.Program );
		if ( name == "stats.publish" )
		{
			var player = args[0].IsPlayer ? SBMotion.Resolve( script, args[0] ) : null;
			var id = player is null ? Guid.Empty : player.Id;
			var published = script.Program.Id + ":" + args[1].Text;
			var gate = store.Grant( id, published );
			var result = store.Call( name, args, named, id, false, RealTime.NowDouble );
			var next = store.Grant( id, published );
			if ( gate != next ) SBHub.Find()?.PublicSamples?.Published( id, published, gate, next );
			return result;
		}
		if ( name != "stats.expose" ) return SBDataValue.Bool( false );
		var key = args[0].Text + "." + args[1].Text;
		var claimed = false;
		foreach ( var other in script.State.Modules.Scripts.Active )
			if ( other != script && other.Enabled( "" ) && other.Program.Enabled && other.Public?.Store?.Exposed.ContainsKey( key ) == true ) { claimed = true; break; }
		var exposed = store.Exposed.Count;
		var reply = store.Call( name, args, named, Guid.Empty, claimed, RealTime.NowDouble );
		var samples = SBHub.Find()?.PublicSamples;
		if ( store.Exposed.Count != exposed && samples is not null ) samples.Dirty = true;
		return reply;
	}

	public void Disconnect( Guid id )
	{
		if ( _views.ContainsKey( id ) ) { _views[id].Recipient.Leave( false ); _views.Remove( id ); }
		Store?.Disconnect( id );
	}

	public static void Baseline( SBHub hub, Connection caller, string module, Guid version )
	{
		if ( !SuperuserHost.IsHostMachine() || caller is null || hub.GameObject.Network.Owner is not null || string.IsNullOrEmpty( module )
			|| module.Length > 48 || !SBParser.IsId( module ) || hub.PublicSamples is null || version == Guid.Empty ) return;
		foreach ( var consumer in hub.PublicSamples.Consumers )
		{
			if ( consumer.Script.Program.Id != module || !consumer._views.ContainsKey( caller.Id ) ) continue;
			var view = consumer._views[caller.Id];
			var now = RealTime.NowDouble;
			if ( now < view.Requested || view.Viewer.Client != caller || view.Recipient.Channel is null || view.Recipient.Version != version
				|| consumer.Script.State.FindPlayer( view.Viewer.Id ) != caller || !consumer.Script.State.SpendRequest( caller )
				|| consumer.Script.Gui.PublicLease( caller, view.Viewer.Id ) != version ) return;
			view.Requested = now + 2;
			view.NeedsBaseline = true;
			hub.PublicSamples.Dirty = true;
			return;
		}
	}

	public static bool Uses( SBProgram program )
	{
		var caps = program.Capabilities;
		return caps.Contains( "local.value" ) || caps.Contains( "gui.value" ) || caps.Contains( "gui.format" )
			|| caps.Contains( "gui.bind" ) || caps.Contains( "gui.showIf" ) || caps.Contains( "gui.tint" ) || caps.Contains( "gui.route" ) || caps.Contains( "gui.shift" );
	}

	public static void Tick( SBHub hub, SuperuserHost host, List<SBInstance> scripts, int peers )
	{
		var samples = hub.PublicSamples;
		if ( samples is null )
		{
			foreach ( var script in scripts )
				if ( script.Gui is not null && Uses( script.Program ) ) { samples = new SBPublicSamples(); hub.PublicSamples = samples; break; }
			if ( samples is null ) return;
		}
		samples.Tick( host, hub, scripts, peers, RealTime.NowDouble );
	}

	public bool Prepare( SBHub hub, long deadline )
	{
		var generation = Script.Designs?.Generation ?? 0;
		if ( _hub != hub.GameObject.Id )
		{
			hub.PublicSamples.Dirty = true;
			foreach ( var view in _views.Values ) view.Recipient.Leave( false );
			_views.Clear();
			Groups.Clear();
			_hub = hub.GameObject.Id;
			Demand = _next = null;
		}
		if ( Demand is null ) Demand = Read( generation );
		else if ( (_next ?? Demand).Generation != generation ) _next = Read( generation );
		if ( _next is null ) return !Demand.Ready && DateTime.UtcNow.Ticks < deadline && Demand.Build( deadline );
		// Viewers keep the values of the last design until this one is ready. Then they change groups like after a
		// change of permissions: what they may not see any more goes first.
		if ( !_next.Ready && (DateTime.UtcNow.Ticks >= deadline || !_next.Build( deadline )) ) return false;
		Demand = _next;
		_next = null;
		return true;
	}

	SBPublicDemand Read( int generation ) => new SBPublicDemand( Script.Program, generation, Script.Designs?.Active, Script.Designs?.Links );

	public void Withdraw( string ticket, int slot, string key )
	{
		foreach ( var group in Groups ) group.Withdraw( ticket, slot, key );
	}

	public void Authorize( SBHub hub, SBPublicSamples samples )
	{
		_stamp++;
		if ( samples.Enabled && Demand.Ready && Script.Program.Enabled && Script.Enabled( "" ) )
			foreach ( var viewer in samples.Roster )
			{
				var player = viewer.Client;
				var grant = Script.Gui.PublicGrant( player.Id );
				if ( grant is null || grant.Mask == 0 || Script.Gui.PublicLease( player, viewer.Id ) == Guid.Empty ) continue;
				var keys = Demand.For( grant.Mask );
				if ( !_views.ContainsKey( player.Id ) )
				{
					var fresh = new SBPublicViewer { Hub = hub, Script = Script, Viewer = viewer };
					fresh.Recipient.Send = fresh.Send;
					_views[player.Id] = fresh;
				}
				var target = _views[player.Id];
				target.Grant = grant;
				var access = new SBPublicAccess { Keys = keys };
				var recipient = target.Recipient;
				if ( Script.Program.Gui.Designs is not null )
				{
					var catalog = SBPublicCatalog.Packet( samples, Script.State, viewer.Id );
					if ( target.CatalogLease != grant.Version || target.Catalog != catalog )
					{
						target.Catalog = catalog;
						target.CatalogLease = grant.Version;
						target.Deliver( grant.Version, catalog );
					}
				}
				if ( !keys.Dynamic && keys.Names.Count == 0 ) continue;
				foreach ( var gate in samples.Permissions.Keys )
					if ( keys.Uses( samples.Permissions[gate] ) && Script.State.Has( viewer.Id, gate ) ) access.Gates.Add( gate );
				if ( samples.Range && keys.Far > 0 && keys.Far < 8192 && viewer.Body.IsValid() )
				{
					var from = viewer.Body.WorldPosition;
					foreach ( var subject in samples.Visible )
						if ( subject.Body.IsValid() && (from - subject.Body.WorldPosition).LengthSquared > keys.Far * keys.Far ) access.Hidden.Add( subject.Ticket );
				}
				recipient.Marks = keys.Buddy && samples.BuddyVersion is not null
					? SBPublicMarks.Encode( samples.Game.Buddies(), viewer.Id, samples.VisibleRows, access.Hidden ) : SBPublicMarks.None;
				SBPublicChannel group = null;
				foreach ( var existing in Groups ) if ( existing.Access.Same( access ) ) { group = existing; break; }
				if ( group is null )
				{
					group = new SBPublicChannel( access );
					group.Skip( samples.Frame.Round );
					Groups.Add( group );
				}
				recipient.Seen = _stamp;
				if ( target.NeedsBaseline ) { recipient.Leave( true ); target.NeedsBaseline = false; }
				recipient.Join( group, grant.Version );
			}
		foreach ( var view in _views.Values )
			if ( view.Recipient.Seen != _stamp ) view.Recipient.Leave( true );
		for ( int i = Groups.Count - 1; i >= 0; i-- )
		{
			var group = Groups[i];
			if ( group.Members.Count == 0 ) { Groups.RemoveAt( i ); continue; }
			samples.Keys.Include( group.Access.Keys );
			samples.Groups.Add( group );
		}
	}
}
