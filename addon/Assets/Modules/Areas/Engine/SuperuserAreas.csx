/// <summary>
/// The host's areas (<see cref="SuperuserAreasSet"/>): read when the map changes, the map's prop-free zones brought in
/// once, saved through the module's files, and asked by every rule check. <see cref="Full"/> is false while only the
/// Gameplay module keeps the areas running (the Area Manager is off): then only the props rules apply, so prop-free
/// zones keep working. Drafts are the <see cref="Builder"/>'s, players' whereabouts the <see cref="Presence"/>'s.
/// </summary>
public sealed class SuperuserAreas
{
	const float MapCheckSeconds = 2f;
	public const string ListName = "areas.list";
	public const string AreaList = "areas.area";
	public const string TeamList = "areas.teams";

	public SuperuserAreasSet Set { get; private set; } = new SuperuserAreasSet();
	public SuperuserAreasBuilder Builder { get; private set; } = new SuperuserAreasBuilder();
	public SuperuserAreasPresence Presence { get; private set; } = new SuperuserAreasPresence();
	/// <summary>Whether the Area Manager runs (every rule) rather than only Gameplay's prop-free zones.</summary>
	public bool Full { get; set; }
	/// <summary>This map's file, null when there is no usable map or it couldn't be read.</summary>
	public string File { get; private set; }
	public bool LegacyFailed { get; private set; }
	/// <summary>The game's support for rules that need it, or null; found once.</summary>
	public SuperuserAreaGame GameSupport { get; private set; }
	/// <summary>The game's teams, or null; found once.</summary>
	public SuperuserAreaTeams Teams { get; private set; }
	bool _mapRead;
	bool _legacyRead;
	bool _found;
	float _checkAt;

	/// <summary>Nothing to do this frame: no area does anything and no map check is due.</summary>
	public bool Idle() => Set.Watched == 0 && !Builder.Any && RealTime.Now < _checkAt;

	/// <summary>The loaded map's name, as the map files are keyed.</summary>
	public static string MapKey( Scene scene )
	{
		var name = "";
		foreach ( var map in scene.GetAllComponents<MapInstance>() )
		{
			if ( string.IsNullOrEmpty( map.MapName ) ) continue;
			if ( name == "" || map.UseMapFromLaunch ) name = map.MapName;
			if ( map.UseMapFromLaunch ) break;
		}
		if ( name == "" && scene.Source is SceneFile source ) name = source.ResourcePath ?? "";
		var hash = name.IndexOf( '#' );
		return (hash < 0 ? name : name.Substring( 0, hash )).Trim().ToLowerInvariant();
	}

	/// <summary>The game's support and teams, looked up once (scripts are all loaded by then).</summary>
	public void Find()
	{
		if ( _found ) return;
		_found = true;
		GameSupport = SuperuserAreasExtensions.FindGame();
		Teams = SuperuserAreasExtensions.FindTeams();
	}

	public void Load( Scene scene )
	{
		_checkAt = RealTime.Now + MapCheckSeconds;
		if ( !_legacyRead ) ReadLegacy();
		var map = MapKey( scene );
		if ( _mapRead && map == Set.Map ) return;
		_mapRead = true;
		Builder.CloseAll();
		Presence.Clear();
		File = null;
		var areas = new List<SuperuserAreaVolume>();
		var imported = false;
		if ( map != "" )
		{
			try
			{
				var key = SuperuserAreasSet.MapFile( map );
				var text = Superuser.ModuleRead( key );
				areas = SuperuserAreasSet.ReadMap( text, map );
				imported = SuperuserAreasSet.WasImported( text );
				File = key;
			}
			catch ( Exception e )
			{
				areas = new List<SuperuserAreaVolume>();
				Log.Error( "Superuser: cannot load the areas of " + map + ": " + e.Message );
			}
		}
		Set.UseMap( map, areas, imported );
		if ( File is not null && !imported ) Import( map );
		Changed( scene );
	}

	void ReadLegacy()
	{
		_legacyRead = true;
		try
		{
			Set.UseLegacy( SuperuserAreasSet.ReadLegacy( Superuser.ModuleRead( SuperuserAreasSet.LegacyFile ) ) );
		}
		catch ( Exception e )
		{
			LegacyFailed = true;
			Set.UseLegacy( new List<SuperuserAreaVolume>() );
			Log.Warning( "Areas: couldn't read volumes: " + e.Message );
		}
	}

	// Once per map: its prop-free zones become areas. The zone file is only read; a failure leaves the zones for the
	// next load and says so in the log (they aren't enforced until then)
	void Import( string map )
	{
		string text;
		List<SuperuserAreaVolume> zones;
		try
		{
			text = Superuser.ModuleRead( SuperuserAreasImport.ZoneFile( map ) );
			zones = SuperuserAreasImport.PropZones( text, map, Set.Local );
		}
		catch ( Exception e )
		{
			Log.Error( "Superuser: cannot bring in the prop-free zones of " + map + ": " + e.Message );
			return;
		}
		if ( zones.Count == 0 )
		{
			Set.UseMap( map, Set.Local, true );
			return;
		}
		var next = Set.Local.ToList();
		next.AddRange( zones );
		if ( next.Count > SuperuserAreasSet.MaxPerMap ) return;
		var problem = Superuser.ModuleWrite( File, SuperuserAreasSet.PackMap( map, next, true ) );
		if ( problem is not null )
		{
			Log.Error( "Superuser: cannot save the prop-free zones of " + map + " as areas: " + problem );
			return;
		}
		Set.UseMap( map, next, true );
		if ( zones.Count > 0 ) Log.Info( $"Superuser: brought {zones.Count} prop-free zones of {map} in as areas." );
	}

	/// <summary>The areas changed: names for autocomplete, the menu's lists.</summary>
	public void Changed( Scene scene )
	{
		Find();
		var host = SuperuserHost.Find( scene );
		if ( host is null || host.State is null ) return;
		foreach ( var name in new[] { "area", "propzone" } )
		{
			var command = host.State.Dispatcher.Find( name );
			if ( command is not null && command.Arguments.Count > 1 ) command.Arguments[1].SuggestText( Set.Names() );
			if ( name == "area" && command is not null && command.Arguments.Count > 2 ) command.Arguments[2].SuggestWords( Words() );
		}
		host.State.Menu.Changed();
		if ( Full ) Superuser.MenuChanged( ListName );
		if ( Full ) Superuser.MenuChanged( AreaList );
		if ( Set.Watched == 0 )
		{
			var net = SuperuserAreasNet.Find( scene );
			if ( net is not null ) Presence.Rest( net );
		}
	}

	// What /area's last words may be: rules and their settings, ranks, teams, game mounts and the areas
	List<string> Words()
	{
		var words = SuperuserAreaRule.Kinds.Split( ',' ).ToList();
		words.AddRange( SuperuserAreaRule.Fields.Split( ',' ) );
		words.AddRange( "everyone,except,only,all,block,allow,pvp".Split( ',' ) );
		words.AddRange( Superuser.Ranks() );
		var titles = new List<string>();
		SuperuserAreasPages.Mounts( words, titles );
		if ( Teams is not null )
		{
			try
			{
				foreach ( var team in Teams.Teams() ?? new List<string>() )
					if ( SuperuserKey.IsValid( (team ?? "").ToLowerInvariant() ) ) words.Add( "team:" + team.ToLowerInvariant() );
			}
			catch ( Exception ) { }
		}
		words.AddRange( Set.Names() );
		return words;
	}

	/// <summary>The host, each frame unless <see cref="Idle"/>: follows map changes, players and drafts.</summary>
	public void Tick( Scene scene, SuperuserAreasNet net )
	{
		if ( RealTime.Now >= _checkAt )
		{
			Find();
			Load( scene );
			Builder.Recheck();
		}
		if ( Full && Set.Watched > 0 ) Presence.Tick( scene, net, this );
		else Presence.Rest( net );
	}

	/// <summary>Saves the older file's areas; null when saved (and in use), else why not.</summary>
	public string SaveLegacy( List<SuperuserAreaVolume> next )
	{
		if ( LegacyFailed ) return "Repair the saved areas and reload the module before editing.";
		if ( next.Count > SuperuserAreasSet.MaxLegacy ) return $"There are already {SuperuserAreasSet.MaxLegacy} areas.";
		var problem = Superuser.ModuleWrite( SuperuserAreasSet.LegacyFile, SuperuserAreasSet.PackLegacy( next ) );
		if ( problem is not null ) return problem;
		Set.UseLegacy( next );
		Changed( Game.ActiveScene );
		return null;
	}

	/// <summary>Saves this map's areas; null when saved (and in use), else why not.</summary>
	public string SaveMap( List<SuperuserAreaVolume> next )
	{
		if ( File is null ) return "No usable map or area file. Check the server log.";
		if ( next.Count > SuperuserAreasSet.MaxPerMap ) return $"This map already has {SuperuserAreasSet.MaxPerMap} areas.";
		var problem = Superuser.ModuleWrite( File, SuperuserAreasSet.PackMap( Set.Map, next, Set.Imported ) );
		if ( problem is not null ) return problem;
		Set.UseMap( Set.Map, next, Set.Imported );
		Changed( Game.ActiveScene );
		return null;
	}

	/// <summary>Saves one area in the file it belongs to (this map's unless it is an older one); null when saved.</summary>
	public string Save( string name, SuperuserAreaVolume replacement, bool inPlace )
	{
		var legacy = !Set.IsLocal( name ) && SuperuserAreasSet.Index( Set.Legacy, name ) >= 0;
		return legacy ? SaveLegacy( SuperuserAreasSet.Replace( Set.Legacy, name, replacement, inPlace ) )
			: SaveMap( SuperuserAreasSet.Replace( Set.Local, name, replacement, inPlace ) );
	}

	/// <summary>A player's team ("" for none, or without a game that has teams).</summary>
	public string TeamOf( Connection player )
	{
		if ( Teams is null || player is null ) return "";
		try { return (Teams.TeamOf( player ) ?? "").ToLowerInvariant(); }
		catch ( Exception ) { return ""; }
	}

	public bool Bypasses( Connection player, List<string> ranks )
	{
		return player is not null && SuperuserAreaRule.Bypasses( ranks, Full && Superuser.Has( player, SuperuserAreasModule.Bypass ) );
	}

	/// <summary>
	/// The area whose rule <paramref name="kind"/> applies to <paramref name="player"/> at <paramref name="at"/>, or null.
	/// Only props rules apply while the Area Manager is off.
	/// </summary>
	public SuperuserAreaVolume Ruling( int kind, Connection player, Vector3 at )
	{
		if ( player is null || (!Full && kind != SuperuserAreaRules.Props) || Set.Watched == 0 ) return null;
		var volume = Set.Winner( kind, at.x, at.y, at.z );
		if ( volume is null ) return null;
		var rule = volume.Rules.Active( kind );
		var ranks = Superuser.DirectRanksOf( player );
		return !Bypasses( player, ranks ) && rule.Applies( ranks, TeamOf( player ) ) ? volume : null;
	}

	/// <summary>Why a prop of this model, owned by <paramref name="owner"/>, with these bounds may not be here; null when it may.</summary>
	public string PropRefusal( Connection owner, string model, Vector3 low, Vector3 high, bool clearing )
	{
		if ( !Set.GuardsProps ) return null;
		var ranks = owner is null ? null : Superuser.DirectRanksOf( owner );
		if ( Bypasses( owner, ranks ) ) return null;
		var volume = Set.PropRefusal( low.x, low.y, low.z, high.x, high.y, high.z, ranks, TeamOf( owner ), model, clearing );
		if ( volume is null ) return null;
		return SuperuserAreasImport.IsPropFree( volume ) ? "This area is prop-free." : "You can't place that prop in " + volume.Name + ".";
	}

	/// <summary>
	/// The smallest move that takes a prop's bounds out of every area that moves props out (sideways, 4 units past
	/// the edge), or zero when none is found: the prop-free zones' way out.
	/// </summary>
	public Vector3 PropExit( Connection owner, string model, Vector3 low, Vector3 high )
	{
		var best = Vector3.Zero;
		var total = Set.Count;
		for ( var i = 0; i < total && i < SuperuserAreasSet.MaxPerMap + SuperuserAreasSet.MaxLegacy; i++ )
		{
			var volume = i < Set.Local.Count ? Set.Local[i] : Set.Legacy[i - Set.Local.Count];
			if ( !volume.Enabled || volume.Rules.Active( SuperuserAreaRules.Props ) is null ) continue;
			best = Nearer( best, new Vector3( volume.HighX - low.x + 4f, 0f, 0f ), owner, model, low, high );
			best = Nearer( best, new Vector3( volume.LowX - high.x - 4f, 0f, 0f ), owner, model, low, high );
			best = Nearer( best, new Vector3( 0f, volume.HighY - low.y + 4f, 0f ), owner, model, low, high );
			best = Nearer( best, new Vector3( 0f, volume.LowY - high.y - 4f, 0f ), owner, model, low, high );
		}
		return best;
	}

	Vector3 Nearer( Vector3 best, Vector3 offset, Connection owner, string model, Vector3 low, Vector3 high )
	{
		if ( best.Length > 0f && offset.Length >= best.Length ) return best;
		return PropRefusal( owner, model, low + offset, high + offset, true ) is null ? offset : best;
	}
}
