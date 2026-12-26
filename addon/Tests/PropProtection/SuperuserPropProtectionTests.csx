/// <summary>Prop protection: what the block-lists catch, buddy limits and their file, and when a leaver's props go.</summary>
public static class SuperuserPropProtectionTests
{
	const string Owner = "76561198000000001";
	const string Friend = "76561198000000002";

	public static List<string> Run()
	{
		var failures = new List<string>();
		Blocklists( failures );
		Buddies( failures );
		Departures( failures );
		Footprints( failures );
		SpawnSafety( failures );
		PhysicsSafety( failures );
		ToolLoad( failures );
		return failures;
	}

	static void Blocklists( List<string> failures )
	{
		var models = SuperuserPropProtectionBlocklist.Parse( " Models/Props/OilDrum.vmdl , crate.vmdl;models/citizen_props/*\nfacepunch.barrel,," );
		Check( failures, "entries are parsed and normalized", models.Count == 4 && models[0] == "models/props/oildrum.vmdl" );
		Check( failures, "an exact path, compiled or not", SuperuserPropProtectionBlocklist.Blocks( models, "models/props/oildrum.vmdl_c" ) );
		Check( failures, "a file name in any folder", SuperuserPropProtectionBlocklist.Blocks( models, "models/dev/crate.vmdl" ) );
		Check( failures, "a file name doesn't match part of another", !SuperuserPropProtectionBlocklist.Blocks( models, "models/dev/bigcrate.vmdl" ) );
		Check( failures, "a folder with a star", SuperuserPropProtectionBlocklist.Blocks( models, "models/citizen_props/chair.vmdl" ) );
		Check( failures, "a cloud ident", SuperuserPropProtectionBlocklist.Blocks( models, "Facepunch.Barrel" ) && !SuperuserPropProtectionBlocklist.Blocks( models, "facepunch.barrels" ) );
		var tools = SuperuserPropProtectionBlocklist.Parse( "remover, BalloonTool" );
		Check( failures, "tools by short or type name", SuperuserPropProtectionBlocklist.BlocksTool( tools, "RemoverTool" )
			&& SuperuserPropProtectionBlocklist.BlocksTool( tools, "BalloonTool" ) && !SuperuserPropProtectionBlocklist.BlocksTool( tools, "WeldTool" ) );
		var exempt = SuperuserPropProtectionBlocklist.Parse( "builder.CloneTool,remover,wire*" );
		Check( failures, "rate exemptions preserve namespaces and never interpret wildcards",
			SuperuserPropProtectionBlocklist.ExemptsTool( exempt, "builder.CloneTool" ) && SuperuserPropProtectionBlocklist.ExemptsTool( exempt, "RemoverTool" )
			&& !SuperuserPropProtectionBlocklist.ExemptsTool( exempt, "other.CloneTool" ) && !SuperuserPropProtectionBlocklist.ExemptsTool( exempt, "WireWiringTool" ) );
		var entities = SuperuserPropProtectionBlocklist.Parse( "dynamite.sent, entities/sents/lights/*" );
		Check( failures, "a pasted entity by its prefab", SuperuserPropProtectionBlocklist.BlocksPrefab( entities, "entities/sents/dynamite.prefab" )
			&& SuperuserPropProtectionBlocklist.BlocksPrefab( entities, "entities/sents/lights/spotlight.prefab" )
			&& !SuperuserPropProtectionBlocklist.BlocksPrefab( entities, "entities/sents/tv/tv.prefab" ) );
		var many = new StringBuilder();
		for ( var i = 0; i < SuperuserPropProtectionBlocklist.MaximumEntries + 10; i++ ) many.Append( $"m{i}.vmdl," );
		Check( failures, "a list is capped", SuperuserPropProtectionBlocklist.Parse( many.ToString() ).Count == SuperuserPropProtectionBlocklist.MaximumEntries );
	}

	static void Buddies( List<string> failures )
	{
		var buddies = new SuperuserPropProtectionBuddies();
		Check( failures, "a buddy is added once", buddies.Add( Owner, Friend ) is null && buddies.Add( Owner, Friend ) is not null );
		Check( failures, "buddies are one way", buddies.Has( Owner, Friend ) && !buddies.Has( Friend, Owner ) );
		var actions = new[] { "physgun", "tool", "use", "damage" };
		var online = new HashSet<string> { Owner, Friend };
		var away = new List<string>();
		var saved = "";
		Func<string, string> write = text => { saved = text; return null; };
		Func<string, string> full = text => "Disk full";
		foreach ( var bad in new[] { "", " ", "all,use", "all+use", "tool,", "tool,,damage", "use+Use", "tools", "physgun,unknown", "damage++tool", "use+tool,damage" } )
			Check( failures, "invalid rights rejected: " + bad, SuperuserPropProtectionBuddies.ParseAccess( bad ) == 0 );
		Check( failures, "all never grants an unknown action", !SuperuserPropProtectionBuddies.Shares( "all", "bypass" ) );
		for ( var mask = 1; mask < 16; mask++ )
		{
			var names = new List<string>();
			for ( var i = 0; i < actions.Length; i++ )
				if ( (mask & (1 << i)) != 0 ) names.Add( actions[i] );
			var choice = names.Count == actions.Length ? "all" : string.Join( "+", names );
			var rights = SuperuserPropProtectionBuddies.ParseAccess( choice );
			Check( failures, "restore with the matching picker choice " + choice, buddies.SaveChange( Owner, Friend, rights, write ) is null
				&& SuperuserPropProtectionBuddies.Describe( rights ) == choice );
			var restored = SuperuserPropProtectionBuddies.Read( saved );
			foreach ( var share in new[] { "", "all", "physgun", "tool", "use", "damage", "use,tool" } )
			{
				var pairs = restored.Pairs( online, away, share );
				foreach ( var action in actions )
				{
					var allowed = names.Contains( action ) && (share == "all" || share.Contains( action ));
					Check( failures, $"host and prediction: {mask}, {share}, {action}",
						restored.Allows( Owner, Friend, share, action ) == allowed
						&& SuperuserPropProtectionBuddies.AllowsPair( pairs, Owner, Friend, action ) == allowed
						&& !SuperuserPropProtectionBuddies.AllowsPair( pairs, Friend, Owner, action ) );
				}
			}
		}
		var limited = SuperuserPropProtectionBuddies.ParseAccess( " DAMAGE, Tool " );
		Check( failures, "updating replaces previous access; /buddy cannot widen it", buddies.SaveChange( Owner, Friend, limited, write ) is null
			&& buddies.Add( Owner, Friend ) is not null && buddies.Allows( Owner, Friend, "all", "damage" )
			&& buddies.Allows( Owner, Friend, "all", "tool" ) && !buddies.Allows( Owner, Friend, "all", "use" ) );
		var other = "76561198000000003";
		Check( failures, "failed new grant has no effect", buddies.SaveChange( Owner, other, limited, full ) is not null && !buddies.Has( Owner, other ) );
		Check( failures, "different owners' grants are independent", buddies.Add( other, Friend ) is null
			&& buddies.Allows( other, Friend, "all", "use" ) && !buddies.Allows( Owner, Friend, "all", "use" ) );
		Check( failures, "different buddies have independent access", buddies.Add( Owner, other ) is null
			&& buddies.Allows( Owner, other, "all", "use" ) && !buddies.Allows( Owner, Friend, "all", "use" ) );
		var before = buddies.Write();
		Check( failures, "failed broadening restores old rights", buddies.SaveChange( Owner, Friend, SuperuserPropProtectionBuddies.All, full ) is not null && buddies.Write() == before );
		Check( failures, "failed removal restores rights and list order", buddies.SaveChange( Owner, Friend, 0, full ) is not null && buddies.Write() == before );
		online.Remove( Owner );
		away.Add( Owner );
		var departing = buddies.Pairs( online, away, "all" );
		Check( failures, "departed owner, online buddy only", SuperuserPropProtectionBuddies.AllowsPair( departing, Owner, Friend, "tool" )
			&& !SuperuserPropProtectionBuddies.AllowsPair( departing, Owner, other, "tool" ) );
		Check( failures, "revoke on host, wire and disk", buddies.SaveChange( Owner, Friend, 0, write ) is null
			&& !buddies.Allows( Owner, Friend, "all", "tool" )
			&& !SuperuserPropProtectionBuddies.AllowsPair( buddies.Pairs( online, away, "all" ), Owner, Friend, "tool" )
			&& !SuperuserPropProtectionBuddies.Read( saved ).Has( Owner, Friend ) );
		buddies = SuperuserPropProtectionBuddies.Read( "{\"version\":1,\"owners\":[{\"steamId\":\"" + Owner + "\",\"buddies\":[\"" + Friend + "\"]}]}" );
		Check( failures, "legacy buddies retain server-capped all", buddies.Allows( Owner, Friend, "all", "damage" )
			&& buddies.Allows( Owner, Friend, "physgun", "physgun" ) && !buddies.Allows( Owner, Friend, "physgun", "damage" ) );
		Check( failures, "not yourself", buddies.Add( Owner, Owner ) is not null );
		for ( var i = 0; i < SuperuserPropProtectionBuddies.MaximumBuddies; i++ ) buddies.Add( Owner, "7656119810000" + (1000 + i) );
		Check( failures, "a list is capped", buddies.Of( Owner ).Count == SuperuserPropProtectionBuddies.MaximumBuddies );
		var read = SuperuserPropProtectionBuddies.Read( buddies.Write() );
		Check( failures, "the file round-trips", read.Has( Owner, Friend ) && read.Of( Owner ).Count == SuperuserPropProtectionBuddies.MaximumBuddies );
		Check( failures, "update at buddy cap", read.SaveChange( Owner, Friend, limited, write ) is null && read.Access( Owner, Friend ) == limited );
		Check( failures, "removing a buddy", read.Remove( Owner, Friend ) && !read.Has( Owner, Friend ) );
		Check( failures, "a newer file is refused", Throws( "{\"version\":3,\"owners\":[]}" ) );
		foreach ( var grant in new[] { Friend, Friend + ":0", Friend + ":x", Friend + ":ff", Friend + ":1," + Friend + ":f", Owner + ":f" } )
			Check( failures, "bad grant refused: " + grant, Throws( "{\"version\":2,\"owners\":[{\"steamId\":\"" + Owner + "\",\"buddies\":\"" + grant + "\"}]}" ) );
		Check( failures, "a bad Steam ID is refused", Throws( "{\"version\":1,\"owners\":[{\"steamId\":\"x\",\"buddies\":[\"" + Friend + "\"]}]}" ) );
	}

	static void Departures( List<string> failures )
	{
		var away = new SuperuserPropProtectionDepartures();
		away.Left( Owner, 1000 );
		away.Left( Friend, 1500 );
		Check( failures, "nobody is due before the time", away.TakeDue( 1599, 600 ).Count == 0 );
		var due = away.TakeDue( 1600, 600 );
		Check( failures, "due after the time, once", due.Count == 1 && due[0] == Owner && away.TakeDue( 1600, 600 ).Count == 0 );
		away.Returned( Friend );
		Check( failures, "a returning player isn't due", away.TakeDue( 99999, 600 ).Count == 0 );
		away.Left( Owner, 1000 );
		Check( failures, "0 minutes never cleans", away.TakeDue( 99999, 0 ).Count == 0 && away.IsAway( Owner ) );
	}

	static void Footprints( List<string> failures )
	{
		var owned = new SuperuserPropProtectionFootprint();
		var chair = "models/studio/wood_chair.vmdl";
		var barrel = "models/props/barrel.vmdl";
		owned.Add( "LightEntity", false, 0 );
		owned.Add( "LightEntity", false, 1 );
		Check( failures, "a class is not a model cleanup target", owned.TopModel == "" && !owned.Models.ContainsKey( "LightEntity" ) );
		owned.Add( chair, true, 3 );
		owned.Add( barrel, true, 0 );
		Check( failures, "top model breaks ties by full path, not insertion order or body count", owned.TopModel == barrel );
		owned.Add( chair, true, 2 );
		Check( failures, "top model follows copy count", owned.TopModel == chair && owned.Models[chair] == 2 );
		Check( failures, "awake bodies and standalone roots count separately", owned.Count == 5 && owned.Awake == 6
			&& owned.AwakeFor( chair ) == 5 && owned.AwakeFor( barrel ) == 0 && owned.AwakeFor( "LightEntity" ) == 1 );
		Check( failures, "owner searches include non-leading paths, titles and classes",
			owned.Matches( "props/barrel.vmdl" ) && owned.Matches( "wood chair" ) && owned.Matches( "lightentity" ) && !owned.Matches( "table" ) );
	}

	static void SpawnSafety( List<string> failures )
	{
		var budget = new SuperuserPropSafety();
		Check( failures, "a paste uses one slot per object", budget.Admit( Owner, 0.9f, 3, 4 ) && !budget.Admit( Owner, 1.1f, 2, 4 ) );
		Check( failures, "a rejected batch costs nothing and the clock doesn't reset at a second boundary",
			budget.Admit( Owner, 1.2f, 1, 4 ) && !budget.Admit( Owner, 1.3f, 1, 4 ) );
		Check( failures, "one owner's burst doesn't block another", budget.Admit( Friend, 1.3f, 4, 4 ) );
		Check( failures, "only expired slots are returned", !budget.Admit( Owner, 2f, 4, 4 ) && budget.Admit( Owner, 2f, 3, 4 ) );
		Check( failures, "a disabled burst check has no effect", budget.Admit( Owner, 2f, 100, 0 ) );
		budget.Reset();
		Check( failures, "teardown releases the budget", budget.Admit( Owner, 2f, 4, 4 ) );
	}

	static void PhysicsSafety( List<string> failures )
	{
		var box = new BBox( Vector3.Zero, new Vector3( 10f, 10f, 10f ) );
		var shift = new Vector3( 1f, 0f, 0f );
		Check( failures, "nearly coincident copies are a stack", SuperuserPropSafety.Embedded( box, new BBox( shift, box.Maxs + shift ) ) );
		Check( failures, "adjacent props and thin contacts aren't a stack",
			!SuperuserPropSafety.Embedded( box, new BBox( shift * 9f, box.Maxs + shift * 9f ) ) );
		Check( failures, "a small nested part isn't a copy", !SuperuserPropSafety.Embedded( box, new BBox( Vector3.Zero, box.Maxs * 0.25f ) ) );
		var velocity = new Vector3( 300f, -400f, 0f );
		var limited = SuperuserPropSafety.Limited( velocity, 250f );
		Check( failures, "the cap preserves direction", limited.x == 150f && limited.y == -200f && limited.z == 0f );
		Check( failures, "slow and uncapped bodies retain velocity",
			SuperuserPropSafety.Limited( velocity, 501f ).y == -400f && SuperuserPropSafety.Limited( velocity, 0f ).x == 300f );
		Check( failures, "invalid and overflowing speeds never enter the solver",
			SuperuserPropSafety.Limited( new Vector3( float.NaN, 1f, 0f ), 100f ).LengthSquared == 0f
			&& SuperuserPropSafety.Limited( new Vector3( float.MaxValue, 0f, 1f ), 100f ).LengthSquared == 0f );
		var result = new SBPropDecision();
		result.Clamp( 32 );
		result.Deny( "protected" );
		result.Clamp( 64 );
		result.Deny( "other" );
		Check( failures, "a competing rule cannot hide a veto or loosen the light limit", result.Denied && result.Reason == "protected" && result.Maximum == 32 );
		var policy = new SBPropPolicy();
		policy.Apply( "physics.limit", new List<SBValue> { new SBValue( "string", "speed" ), new SBValue( "number", "600" ) } );
		policy.Apply( "physics.limit", new List<SBValue> { new SBValue( "string", "speed" ), new SBValue( "number", "1800" ) } );
		Check( failures, "combined speed limit", SuperuserPropSafety.Limited( new Vector3( 700, 0, 0 ), policy.MaxSpeed ).x == 600 );
	}

	static void ToolLoad( List<string> failures )
	{
		var budget = new SuperuserPropSafety();
		Check( failures, "rolling windows isolate owners and recover on the boundary", budget.Admit( Owner, 1f, 2, 2, 2f )
			&& !budget.Admit( Owner, 2.5f, 1, 2, 2f ) && budget.Admit( "76561198001230001", 2.5f, 1, 2, 2f ) && budget.Admit( Owner, 3f, 1, 2, 2f ) );
		var guard = new SBFrameLoad( SBFrameLoad.Noticeable, 1, 75, 8 );
		var now = Run( guard, 0, 240, 0.0042 );
		now = Run( guard, now, 240, 0.0073 );
		Check( failures, "a drop from 240 to 137 updates a second is not lag", !guard.Lagging );
		now = Run( guard, now, 1, 10 );
		Check( failures, "one long freeze is not lag", !guard.Lagging );
		now = Run( guard, now, 600, 0.0042 );
		now = Run( guard, now, 12, 0.1 );
		Check( failures, "sustained slow updates are lag", guard.Lagging );
		Run( guard, now, 260, 0.0042 );
		Check( failures, "normal updates end it", !guard.Lagging );

		guard = new SBFrameLoad( 100, 3, 0, 3 );
		now = Run( guard, 0, 16, 0.12 );
		Check( failures, "lag shorter than the chosen time does not count", !guard.Lagging );
		now = Run( guard, now, 10, 0.12 );
		Check( failures, "lag past the chosen time counts", guard.Lagging );
		now = Run( guard, now, 200, 0.0167 );
		Check( failures, "the chosen guard recovers", !guard.Lagging );
		for ( var i = 0; i < 30; i++ )
		{
			now = Run( guard, now, 1, 0.15 );
			now = Run( guard, now, 60, 0.0167 );
			if ( guard.Lagging ) failures.Add( "PropProtection: a hitch every second was called lag" );
		}

		var policy = new SBPropPolicy();
		policy.Apply( "performance.relieve", new List<SBValue> { SBDataValue.Text( "remove" ), SBDataValue.Int( 40 ) } );
		Check( failures, "one subscriber may remove", policy.Relief == "remove" && policy.ReliefLimit == 40 );
		policy.Apply( "performance.relieve", new List<SBValue> { SBDataValue.Text( "freeze" ), SBDataValue.Int( 90 ) } );
		Check( failures, "the gentler action and lower limit win", policy.Relief == "freeze" && policy.ReliefLimit == 40 );
	}

	static double Run( SBFrameLoad guard, double now, int updates, double seconds )
	{
		if ( now == 0 ) guard.SampleLoad( 0 );
		for ( var i = 0; i < updates; i++ ) guard.SampleLoad( now += seconds );
		return now;
	}

	static bool Throws( string text )
	{
		try
		{
			SuperuserPropProtectionBuddies.Read( text );
			return false;
		}
		catch ( Exception )
		{
			return true;
		}
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "PropProtection: " + what );
	}
}
