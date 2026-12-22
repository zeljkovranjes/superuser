/// <summary>One per host-owned hub. No client RPC requests, saved settings, script callbacks or client execution.</summary>
public sealed class SBHud
{
	SuperuserRateLimiter _recipients = new SuperuserRateLimiter( 10, 2 );
	SuperuserRateLimiter _actors = new SuperuserRateLimiter( 5, 1 );
	SuperuserRateLimiter _groups = new SuperuserRateLimiter( 2, 0.25 );
	Dictionary<string, HashSet<Guid>> _sent = new Dictionary<string, HashSet<Guid>>();
	SBHudScreen _screen;

	public static SBValue Call( SBInstance instance, string name, List<SBValue> args )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		var state = instance.State;
		if ( !SuperuserHost.IsHostMachine() || host is null || host.State != state || !state.IsReady || instance.Failed
			|| !state.Modules.Scripts.Active.Contains( instance ) ) throw new Exception( "No active HUD host." );
		if ( !instance.IsCommand && !instance.IsJoin || !SBOverrides.Allowed( state, "hud" )
			|| (name == "hud.names" || name == "hud.badge") && !SBOverrides.Allowed( state, "nametags" ) ) return Answer( false );
		var hub = SBHub.Ensure( host );
		return Answer( hub.Hud.Project( hub, instance, name, args ) );
	}

	static SBValue Answer( bool sent ) => new SBValue( "bool", sent ? "true" : "false" );

	bool Project( SBHub hub, SBInstance instance, string name, List<SBValue> args )
	{
		var state = instance.State;
		var id = instance.Program.Id;
		var now = RealTime.NowDouble;
		var badge = name == "hud.badge";
		var group = name == "hud.announce" || badge;
		var target = "";
		Connection player = null;
		if ( name != "hud.announce" )
		{
			if ( args[0].Kind != "player" || !SuperuserSteamId.IsValid( args[0].Text ) ) return false;
			target = args[0].Text;
			player = state.FindPlayer( target );
			if ( player is null || SuperuserHostState.PlayerId( player ) != target ) return false;
		}

		// On join a project can configure only that player's personal view. No borrowed command or chat sender.
		if ( instance.IsJoin )
		{
			if ( group || !instance.Named( args[0] ) || !_recipients.Allow( target, now, 1 ) ) return false;
			var welcome = SBHudPacket.Project( id, name, args, Guid.Empty );
			if ( welcome is null ) return false;
			Send( hub, player, welcome );
			return true;
		}

		var caller = instance.Caller;
		var actor = SuperuserHostState.PlayerId( caller );
		if ( actor is null || state.FindPlayer( actor ) != caller || state.Invocation is null || state.Invocation.Caller != caller
			|| state.Invocation.Refusal != "" || !_actors.Allow( actor, now, 1 ) ) return false;
		var staff = group || actor != target;
		var summary = "[sBreen: " + id + "] " + name;
		if ( staff && (!state.Has( actor, SuperuserPermissions.ModulesManage ) || state.IsMigrated
			|| name == "hud.meters" || name == "hud.names" || state.Vanish.IsVanished( actor )
			|| (target != "" && target != actor && (!instance.Named( args[0] ) || state.Vanish.IsVanished( target )
				|| !SBHudPacket.MayTarget( state.Resolver, actor, target )))) )
		{
			state.AuditRefusal( actor + "|hud", actor, caller.DisplayName, name, summary, null, "HUD permission or immunity denied." );
			state.Invocation.Refuse( "denied", "HUD permission or immunity denied." );
			return false;
		}
		var packet = SBHudPacket.Project( id, name, args, badge ? player.Id : Guid.Empty );
		if ( packet is null || group && !_groups.Allow( id, now, 1 ) ) return false;

		var audience = new List<Connection>();
		var targets = new List<string>();
		if ( badge ) targets.Add( target );
		if ( group )
		{
			// No unfiltered broadcast, and no truncation of the audited set. Badges are never shown on yourself.
			foreach ( var recipient in state.Players() )
			{
				var key = SuperuserHostState.PlayerId( recipient );
				if ( key is null || badge && key == target || state.Vanish.IsVanished( key )
					|| actor != key && !SBHudPacket.MayTarget( state.Resolver, actor, key ) || !_recipients.Has( key, now, 1 ) ) continue;
				if ( targets.Count >= SuperuserAuditEntry.MaximumTargets ) return false;
				audience.Add( recipient );
				targets.Add( key );
			}
			if ( audience.Count == 0 ) return false;
		}
		else
		{
			if ( !_recipients.Has( target, now, 1 ) ) return false;
			audience.Add( player );
			targets.Add( target );
		}

		// Never journal user text. Require an audit entry and, before affecting others, a durable intent.
		var operation = Guid.NewGuid().ToString();
		var intent = state.Audit( operation, SuperuserAuditStage.Intent, actor, caller.DisplayName, name, summary, targets, "", "" );
		if ( intent is null ) return false;
		var sent = false;
		if ( staff ) state.Journal.Begin( intent );
		try
		{
			if ( staff && state.Journal.WriteIntent( state.Store ) is not null ) return false;
			foreach ( var recipient in audience )
			{
				if ( !_recipients.Allow( SuperuserHostState.PlayerId( recipient ), now, 1 ) ) return false;
				Send( hub, recipient, packet );
			}
			sent = true;
			return true;
		}
		finally
		{
			var outcome = state.Audit( operation, SuperuserAuditStage.Outcome, actor, caller.DisplayName, name, summary, targets,
				sent ? "success" : "failed", sent ? "HUD sent." : "HUD unavailable." );
			if ( staff ) state.Journal.End( state.Store, outcome );
		}
	}

	void Send( SBHub hub, Connection player, SBHudPacket packet )
	{
		var module = packet.Module;
		if ( !_sent.ContainsKey( module ) ) _sent[module] = new HashSet<Guid>();
		var touched = _sent[module];
		if ( packet.Kind == "names" || packet.Kind == "badge" ) _hadTags = true;
		if ( packet.Kind == "clear" ) touched.Remove( player.Id );
		else if ( packet.Kind != "clearTags" )
		{
			if ( touched.Count >= SuperuserArgumentParser.MaximumOnlinePlayers )
				foreach ( var old in touched.ToList() ) if ( Connection.Find( old ) is null ) touched.Remove( old );
			touched.Add( player.Id );
		}
		if ( player == Connection.Local ) Receive( hub, module, packet.Kind, packet.Title, packet.Text, packet.Seconds, packet.Value, packet.Subject );
		else using ( Rpc.FilterInclude( player ) ) hub.ShowHud( module, packet.Kind, packet.Title, packet.Text, packet.Seconds, packet.Value, packet.Subject );
	}

	bool _hadTags;
	public void Refresh( SuperuserHostState state )
	{
		if ( _sent.Count == 0 ) return;
		if ( !SBOverrides.Allowed( state, "hud" ) )
		{
			foreach ( var id in _sent.Keys.ToList() ) Stop( id );
			_hadTags = false;
			return;
		}
		if ( !_hadTags || SBOverrides.Allowed( state, "nametags" ) ) return;
		var hub = SBHub.Find();
		if ( hub is null ) return;
		foreach ( var pair in _sent )
		{
			var packet = new SBHudPacket { Module = pair.Key, Kind = "clearTags" };
			foreach ( var player in Connection.All )
				if ( pair.Value.Contains( player.Id ) ) Send( hub, player, packet );
		}
		_hadTags = false;
	}

	public static void Stop( string id )
	{
		if ( !SuperuserHost.IsHostMachine() ) return;
		var hub = SBHub.Find();
		if ( hub is null || !hub.Hud._sent.ContainsKey( id ) ) return;
		var packet = new SBHudPacket { Module = id, Kind = "clear" };
		var touched = hub.Hud._sent[id];
		foreach ( var player in Connection.All )
			if ( touched.Contains( player.Id ) ) hub.Hud.Send( hub, player, packet );
		hub.Hud._sent.Remove( id );
	}

	public void Receive( SBHub hub, string module, string kind, string title, string text, int seconds, int value, Guid subject )
	{
		if ( Connection.Local is null || Connection.Local.IsDedicatedServer || SuperuserHost.IsEditing( hub.Scene )
			|| Networking.IsActive && hub.GameObject.Network.Owner is not null || SBHub.Find() != hub ) return;
		var packet = new SBHudPacket { Module = module, Kind = kind, Title = title, Text = text, Seconds = seconds, Value = value, Subject = subject };
		if ( !packet.Valid() ) return;
		if ( _screen is null || !_screen.IsValid() || _screen.GameObject.IsDestroyed )
		{
			if ( kind == "clear" || seconds == 0 && value == 0 ) return;
			_screen = SBHudScreen.Create( hub );
		}
		_screen.Apply( packet );
	}

	public void Reset()
	{
		if ( _screen is not null && _screen.IsValid() ) _screen.GameObject.Destroy();
		_screen = null;
		_sent.Clear();
	}
}
