/// <summary>Low-level ownership, physics and saved buddy data. No install entry point or discovery.</summary>
public sealed class SBPropService : SBPropHost
{
	SuperuserPropProtectionDiagnostics _diagnostics;
	const float TraceDistance = 4096f;

	public override void Install( SuperuserHostState state, List<SBInstance> users, bool start )
	{
		var policy = new SuperuserPropProtectionSettings( users );
		var net = Ensure( Game.ActiveScene );
		if ( !start && net.IsRunning )
		{
			net.State.Configure( policy );
			net.PublishPolicy();
			return;
		}
		_diagnostics = new SuperuserPropProtectionDiagnostics();
		string problem = null;
		var buddies = new SuperuserPropProtectionBuddies();
		try
		{
			buddies = LoadBuddies( state );
		}
		catch ( Exception e )
		{
			problem = e.Message;
			Log.Warning( $"Superuser: prop protection couldn't read its buddy list, so buddies can't change until it's fixed: {problem}" );
		}

		net.Begin( buddies, problem, policy );
	}

	// The networked object: kept from an earlier start (its state with it) or spawned now, kept out of map cleanups
	static SuperuserPropProtectionNet Ensure( Scene scene )
	{
		var net = SuperuserPropProtectionNet.Find( scene );
		if ( net is not null ) return net;
		var holder = scene.CreateObject( true );
		holder.Name = "Superuser Prop Protection";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved;
		Superuser.Own( holder );
		net = holder.Components.Create<SuperuserPropProtectionNet>();
		if ( Networking.IsActive ) holder.NetworkSpawn( true, null );
		return net;
	}

	public override void Stop()
	{
		var net = SuperuserPropProtectionNet.Find( Game.ActiveScene );
		if ( net is not null ) net.End();
	}

	public override string MenuPage( Connection caller, string list, string key, string search, int page )
	{
		var net = SuperuserPropProtectionNet.Find( Game.ActiveScene );
		if ( net is null || !net.IsRunning ) return null;
		var props = net.State.Props;
		if ( !SBOwnershipGate.Has( caller, SBPropContract.Owner ) ) return null;
		if ( list == "owners" ) return _diagnostics.Owners( props, caller, key, search, page );
		if ( list == "models" ) return _diagnostics.Models( props, caller, key, search, page );
		if ( list == "events" && key == "" ) return SuperuserPropProtectionDiagnostics.Events( props.Activity );
		return null;
	}

	public override void Execute( string name, List<SBValue> args, Connection caller, SBProgram program )
	{
		var permission = SBPropContract.Permission( name );
		if ( !SBOwnershipGate.Has( caller, permission ) )
		{
			Superuser.Refuse( "denied", "Prop protection permission required." );
			return;
		}
		var net = SuperuserPropProtectionNet.Find( Game.ActiveScene );
		if ( net is null || !net.IsRunning )
		{
			Superuser.Refuse( "unsupported", "Prop protection isn't running." );
			return;
		}

		var state = net.State;
		if ( state.Props.Cleaning && permission == SBPropContract.Clean )
		{
			Superuser.Refuse( "conflict", "A prop cleanup or freeze is already running. Wait for it to finish." );
			return;
		}
		switch ( name )
		{
			case "ownership.inspect":
				PropOwner( state, caller );
				break;
			case "ownership.remove":
			case "ownership.freeze":
				ManageProps( state, caller, args[0].Text, name == "ownership.freeze" );
				break;
			case "ownership.removeModel":
				CleanModel( state, caller, args[0].Text );
				break;
			case "ownership.removeCategory":
				CleanCategory( state, caller, args[0].Text.ToLowerInvariant(), args[1].Text.ToLowerInvariant(), args[2].Text );
				break;
			case "ownership.grant":
			case "ownership.revoke":
				Befriend( net, caller, program, args, name == "ownership.revoke" );
				break;
			case "ownership.list":
				ListBuddies( state, caller, program );
				break;
		}
	}

	public override void Join( Connection player )
	{
		var net = SuperuserPropProtectionNet.Find( Game.ActiveScene );
		if ( net is not null && net.IsRunning ) net.State.Joined( player );
	}

	public override void Leave( Connection player )
	{
		_diagnostics.Left( player );
		var net = SuperuserPropProtectionNet.Find( Game.ActiveScene );
		if ( net is not null && net.IsRunning ) net.State.Left( player );
	}

	// ---- Commands

	static void PropOwner( SuperuserPropProtectionState state, Connection caller )
	{
		var player = caller is null ? null : Player.FindForConnection( caller );
		if ( player is null )
		{
			Superuser.Refuse( "unsupported", "Look at a prop in the game, then run this." );
			return;
		}

		var eye = player.EyeTransform;
		var trace = player.Scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * TraceDistance ).IgnoreGameObjectHierarchy( player.GameObject ).Run();
		var hit = trace.Hit ? trace.GameObject : null;
		if ( hit is null )
		{
			Superuser.Refuse( "notfound", "You aren't looking at anything." );
			return;
		}

		var record = state.Props.Get( hit.Root );
		if ( record is null || !record.IsOwned )
		{
			Superuser.Reply( "Nobody owns that: it's part of the map or was spawned without an owner." );
			return;
		}

		Superuser.Reply( $"{Who( state, record.Owner, caller )} ({record.Owner}) owns that{Model( record )}, tracked for {Minutes( RealTime.Now - record.TrackedAt )}.{Away( state, record.Owner )}" );
	}

	static void ManageProps( SuperuserPropProtectionState state, Connection caller, string target, bool freeze )
	{
		if ( freeze && !SBOwnershipGate.Has( caller, SBPropContract.Owner ) )
		{
			Superuser.Refuse( "denied", "Only staff with prop owner access can freeze props." );
			return;
		}
		if ( !SBOwnershipGate.MayClean( caller, target ) )
		{
			Superuser.Refuse( "denied", "Target protected by rank immunity." );
			return;
		}
		if ( Superuser.IsHidden( target, caller ) )
		{
			Superuser.Refuse( "nochange", $"{target} has no props." );
			return;
		}

		var name = Who( state, target, caller );
		var queued = state.Props.QueueCleanup( caller, freeze ? "freeze" : "owner", target, name );
		if ( queued == 0 ) Superuser.Refuse( "nochange", freeze ? $"{name} has no movable spawned props to freeze." : $"{name} has no removable props." );
		else Superuser.Reply( freeze ? $"Queued {queued} props of {name} to freeze." : $"Queued {queued} objects of {name} for cleanup." );
	}

	static void CleanCategory( SuperuserPropProtectionState state, Connection caller, string category, string confirmation, string source )
	{
		if ( !SBOwnershipGate.Has( caller, SBPropContract.Owner ) )
		{
			Superuser.Refuse( "denied", "Only staff with prop owner access can clear a category." );
			return;
		}
		if ( (category != "props" && category != "npcs" && category != "npc") || (category == "npc") != (source != "") || confirmation != "confirm" )
		{
			Superuser.Refuse( "invalid", "Choose a category or an exact NPC type in Performance." );
			return;
		}
		var what = category == "props" ? "props" : category == "npcs" ? "NPCs" : source;
		var queued = state.Props.QueueCleanup( caller, category, source, what );
		if ( queued == 0 ) Superuser.Refuse( "nochange", $"No removable objects in {what}." );
		else Superuser.Reply( $"Queued {queued} objects from {what} for cleanup." );
	}

	void CleanModel( SuperuserPropProtectionState state, Connection caller, string token )
	{
		var path = _diagnostics.TakeModel( caller, token );
		if ( path is null )
		{
			Superuser.Refuse( "invalid", "Select the model again in Performance. That confirmation is no longer valid." );
			return;
		}
		if ( !SBOwnershipGate.Has( caller, SBPropContract.Owner ) )
		{
			Superuser.Refuse( "denied", "You can't see prop owners." );
			return;
		}

		var queued = state.Props.QueueCleanup( caller, "model", path, path );
		if ( queued == 0 ) Superuser.Refuse( "nochange", $"No copies of {path} that you can remove." );
		else Superuser.Reply( $"Queued {queued} copies of {path} for cleanup." );
	}

	static string AccessUsage( SBProgram program )
	{
		var grant = SBPropContract.SharingCommand( program, "ownership.grant", 2, "" );
		if ( grant is null ) return "Choose all, physgun, tool, use, damage or a combination.";
		var rights = grant.Args[1];
		if ( rights.Type == "enum" )
		{
			var choices = "," + rights.Choices + ",";
			if ( !choices.Contains( ",all," ) || !choices.Contains( ",physgun+use," ) )
				return $"Use /{grant.Name} <player> with one of: " + rights.Choices.Replace( ",", ", " ) + ".";
		}
		return $"Use /{grant.Name} <player> all or choose physgun, tool, use, damage or a combination. Example: /{grant.Name} Alex physgun+use.";
	}

	static void Befriend( SuperuserPropProtectionNet net, Connection caller, SBProgram program, List<SBValue> args, bool remove )
	{
		var state = net.State;
		if ( !remove && !state.Settings.BuddiesOn )
		{
			var revoke = SBPropContract.SharingCommand( program, "ownership.revoke", 1, "" );
			Superuser.Refuse( "unsupported", "Buddies are turned off on this server." + (revoke is null ? "" : $" You can still use /{revoke.Name}.") );
			return;
		}

		if ( state.BuddiesProblem is not null )
		{
			Superuser.Refuse( "failed", "The saved buddy list couldn't be read, so it can't change until an admin fixes it: " + state.BuddiesProblem );
			return;
		}

		var owner = caller.SteamId.ToString();
		var buddy = args[0].Text;
		if ( owner == buddy )
		{
			Superuser.Refuse( "invalid", "You can always touch your own props." );
			return;
		}
		var previous = state.Buddies.Access( owner, buddy );
		// A grant without an explicit access argument only adds. It never upgrades an existing restricted grant.
		var add = !remove && args.Count == 1;
		var access = remove ? 0 : add ? SuperuserPropProtectionBuddies.All : SuperuserPropProtectionBuddies.ParseAccess( args[1].Text );
		if ( !remove && access == 0 )
		{
			Superuser.Refuse( "invalid", AccessUsage( program ) );
			return;
		}

		var name = Who( state, buddy, caller );
		if ( previous == access || (add && previous != 0) )
		{
			Superuser.Refuse( "nochange", remove ? $"{name} isn't your buddy." : $"{name} is already your buddy: {AccessLabel( state, previous )}. {AccessUsage( program )}" );
			return;
		}

		var host = SuperuserHost.Find( Game.ActiveScene ).State;
		var unsaved = state.Buddies.SaveChange( owner, buddy, access, text => host.WriteModuleData( BuddyStorage, "buddies", text ) );
		if ( unsaved is not null )
		{
			Superuser.Refuse( "failed", "Not saved: " + unsaved );
			return;
		}

		net.PublishBuddies();
		var label = AccessLabel( state, access );
		Superuser.Reply( remove ? $"{name} is no longer your buddy." : $"{name}'s buddy access to your props: {label}." );
		var undo = SBPropContract.UndoShare( program, buddy, previous, remove );
		if ( undo != "" ) Superuser.Undo( undo );
		var online = Superuser.IsHidden( buddy, caller ) ? null : host.FindPlayer( buddy );
		if ( online is not null && !Superuser.IsHidden( owner, online ) )
			Superuser.Notify( online, remove ? $"{caller.DisplayName} took you off their buddies." : $"Your buddy access to {caller.DisplayName}'s props: {label}." );
	}

	static string AccessLabel( SuperuserPropProtectionState state, int access )
	{
		var saved = SuperuserPropProtectionBuddies.Describe( access );
		if ( !state.Settings.BuddiesOn ) return saved + " (buddies disabled)";
		var active = access & SuperuserPropProtectionBuddies.ParseAccess( state.Settings.BuddyShare );
		return active == access ? saved : saved + " (server allows: " + SuperuserPropProtectionBuddies.Describe( active ) + ")";
	}

	static void ListBuddies( SuperuserPropProtectionState state, Connection caller, SBProgram program )
	{
		if ( state.BuddiesProblem is not null )
		{
			Superuser.Refuse( "failed", "The saved buddy list couldn't be read. Ask an admin to fix it." );
			return;
		}

		var owner = caller.SteamId.ToString();
		var buddies = state.Buddies.Of( owner );
		if ( buddies.Count == 0 )
		{
			var add = SBPropContract.SharingCommand( program, "ownership.grant", 1, "" );
			var hint = add is null ? "" : $" Add one with /{add.Name} <player>.";
			Superuser.Reply( state.Settings.BuddiesOn ? "You have no buddies." + hint + " " + AccessUsage( program ) : "You have no buddies. Buddies are disabled." );
			return;
		}

		var names = new List<string>();
		foreach ( var buddy in buddies )
			names.Add( Who( state, buddy, caller ) + ": " + AccessLabel( state, state.Buddies.Access( owner, buddy ) ) );
		Superuser.Reply( "Your buddies: " + string.Join( "; ", names ) + "." );
	}

	// ---- Buddies on disk

	// One journaled store for all providers, including servers that no longer install the original module.
	const string BuddyStorage = "propprotection";

	static SuperuserPropProtectionBuddies LoadBuddies( SuperuserHostState state )
	{
		var text = state.ReadModuleData( BuddyStorage, "buddies" );
		if ( string.IsNullOrEmpty( text ) ) return new SuperuserPropProtectionBuddies();
		return SuperuserPropProtectionBuddies.Read( text );
	}

	// ---- Wording

	// A player hidden from the viewer (vanished) reads as if offline
	static string Who( SuperuserPropProtectionState state, string steamId, Connection viewer )
	{
		var online = Superuser.IsHidden( steamId, viewer ) ? null : SuperuserPropProtectionState.Online( steamId );
		if ( online is not null ) return online.DisplayName;
		var owned = state.Props.OwnedBy( steamId );
		return owned.Count > 0 && owned[0].OwnerName != "" ? owned[0].OwnerName : steamId;
	}

	static string Model( SuperuserPropProtectionProp record )
	{
		var body = record.Body;
		var model = body.IsValid() ? body.Model : null;
		return model is null ? "" : " (" + model.ResourcePath + ")";
	}

	static string Away( SuperuserPropProtectionState state, string owner )
	{
		if ( !state.Departures.IsAway( owner ) ) return "";
		var away = SuperuserPropProtectionState.Now() - state.Departures.LeftAt( owner );
		var cleanup = state.Settings.CleanupSeconds;
		var unlock = state.Settings.AfterLeave == SBPropPolicy.AfterLeaveUnlock;
		var due = cleanup <= 0 ? " Their props stay protected until removed by hand."
			: $" Their props {(unlock ? "are unlocked" : "go")} in {Minutes( Math.Max( 0, cleanup - away ) )}.";
		return $" They left {Minutes( away )} ago.{due}";
	}

	static string Minutes( double seconds )
	{
		var minutes = (long)(seconds / 60.0);
		return minutes < 1 ? "under a minute" : minutes == 1 ? "1 minute" : $"{minutes} minutes";
	}
}
