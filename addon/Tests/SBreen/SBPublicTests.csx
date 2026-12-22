public sealed class SBPublicTests : SBHost
{
	const string Player = "76561198000000001";
	const string Gate = "clinic.vitals";
	readonly Guid _connection = Guid.NewGuid();
	SBPublicStore _store;

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		return _store.Call( name, args, named, name == "stats.publish" && SBDataValue.Handle( args[0] ) == Player ? _connection : Guid.Empty, false, 1 );
	}

	public static List<string> Script()
	{
		var failures = new List<string>();
		var program = SBCompiler.Compile( "module \"clinic\" {} on(\"permissions\")(){permission.declare(\"clinic.vitals\",\"Vitals\",\"Read vitals\",\"admin\")} "
			+ "on(\"join\")(p){stats.publish(p,\"health\",75,perm:\"clinic.vitals\") stats.expose(\"Runner\",\"Stamina\",perm:\"clinic.vitals\")} "
			+ "gui.surface(\"main\",layer:\"hud\") on(\"gui.render\")(s){let p=local.at(0) gui.text(local.value(p,\"clinic:health\")+\"/\"+local.value(p,\"Runner.Stamina\")+\"/\"+local.value(p,\"health\"))}" );
		var host = new SBPublicTests { _store = new SBPublicStore( program ) };
		foreach ( var handler in program.Events ) if ( handler.Name == "join" )
			SBVm.Run( handler, new Dictionary<string, SBValue> { ["p"] = new SBValue( "player", Player ) }, host );
		var store = host._store;
		if ( !store.Exposed.ContainsKey( "Runner.Stamina" ) || store.Exposed["Runner.Stamina"] != Gate ) failures.Add( "The script lost its exposure grant." );
		var row = new SBPublicRow();
		store.Project( host._connection, row );
		row.Set( "Runner.Stamina", "39", Gate );
		row.Number( SBPublicRow.Health, 0 );
		var version = Guid.NewGuid();
		var cache = new SBPublicCache( version );
		var ticket = host._connection.ToString();
		var view = new SBPublicView { Allowed = key => key == Gate };
		view.Prune( new HashSet<string> { ticket } );
		view.Project( ticket, row );
		var data = new SBGuiReadout { Count = 1, Public = cache };
		data.Players.Add( new SBGuiPlayer { Id = Player, Ticket = ticket } );
		var client = SBCompiler.Compile( program.GuiSource );
		var run = new SBGuiRun( client, client.Gui.Surfaces["main"], new SBGuiState(), data );
		if ( !cache.Receive( version, view.Packet() ) || !run.Render( 1 ) || run.Tree.Ordered[0].Text != "75/39/0" ) failures.Add( "Script could not resolve the qualified publication, property or real zero." );
		view.Allowed = key => false;
		if ( !view.Revoke() ) failures.Add( "Could not withdraw a permission." );
		view.Project( ticket, row );
		run.Dirty = true;
		if ( !cache.Receive( version, view.Packet() ) || !run.Render( 2 ) || run.Tree.Ordered[0].Text != "//0" ) failures.Add( "Revoked values reached GUI output." );
		return failures;
	}

	static void Limits( List<string> failures )
	{
		var program = new SBProgram { Id = "clinic" };
		program.Permissions.Add( Gate );
		var store = new SBPublicStore( program );
		var id = Guid.NewGuid();
		var number = SBDataValue.Int( 1 );
		var text = new string( 'x', 128 );
		foreach ( var key in new string[] { "", ":", "a:b", "team.health", "1x", "v\n", "Upper", new string( 'a', 49 ) } )
			if ( store.Publish( id, key, number, "", 0 ) ) failures.Add( "Accepted invalid key: " + key );
		if ( store.Publish( Guid.Empty, "hp", number, "", 0 ) || store.Publish( id, "hp", number, "other.read", 0 )
			|| store.Publish( id, "hp", number, "clinic.unknown", 0 ) || store.Publish( id, "hp", new SBValue( "player", Player ), "", 0 )
			|| store.Publish( id, "hp", SBDataValue.Text( text + "!" ), "", 0 ) || store.Publish( id, "hp", SBDataValue.Text( "a\nb\t1" ), "", 0 ) ) failures.Add( "Accepted an absent subject, unknown gate, non-scalar, oversized value or control." );
		for ( var i = 0; i < 16; i++ )
		{
			program.Capabilities.Add( "game.property:Vitals.Attr" + i );
			if ( !store.Publish( id, "k" + i, SBDataValue.Text( text ), Gate, 0 ) || !store.Expose( "Vitals", "Attr" + i, Gate, false ) ) failures.Add( "Rejected a valid field before reaching its limit." );
		}
		program.Capabilities.Add( "game.property:Vitals.More" );
		if ( store.Expose( "Vitals", "More", "", false ) || store.Publish( id, "k16", number, "", 0 ) || !store.Publish( Guid.NewGuid(), "k16", number, "", 0 )
			|| !store.Publish( id, "k0", SBDataValue.Text( "" ), "", 0 ) || !store.Publish( id, "k16", number, "", 0 ) ) failures.Add( "A key limit crossed subjects, or clearing a key did not free its slot." );
		var other = new SBPublicStore( program );
		program.Capabilities.Add( "game.property:Vitals.PrivateToken" );
		if ( other.Expose( "Vitals", "PrivateToken", "", false ) || other.Expose( "Vitals", "Missing", "", false ) || other.Expose( "Vitals", "More", "other.read", false )
			|| other.Expose( "Vitals", "More", "", true ) || store.Expose( "Vitals", "Attr0", "", false ) ) failures.Add( "Unapproved, unsafe or duplicate property exposure bypassed its gate." );
		for ( int i = 0; i < 128; i++ ) if ( !other.Publish( id, "a", SBDataValue.Int( i ), "", 0 ) ) failures.Add( "Rejected a write inside the burst limit." );
		if ( other.Publish( id, "b", number, "", 4.99 ) || !other.Publish( id, "b", number, "", 5 ) ) failures.Add( "Incorrect write window." );
	}

	static void Delivery( List<string> failures )
	{
		var one = new SBPublicStore( new SBProgram { Id = "one" } );
		var two = new SBPublicStore( new SBProgram { Id = "two" } );
		var id = Guid.NewGuid();
		var ticket = id.ToString();
		one.Publish( id, "role", SBDataValue.Text( "builder" ), "", 0 );
		two.Publish( id, "role", SBDataValue.Text( "guard" ), "", 0 );
		var row = new SBPublicRow();
		one.Project( id, row );
		two.Project( id, row );
		row.Set( "role", "player" );
		row.Set( "Vitals.Stamina", "withheld", Gate );
		row.Number( SBPublicRow.Speed, double.NaN );
		var view = new SBPublicView();
		view.Prune( new HashSet<string> { ticket } );
		var version = Guid.NewGuid();
		var cache = new SBPublicCache( version );
		view.Project( ticket, row );
		var packet = view.Packet();
		if ( packet.Contains( "withheld" ) || packet.Contains( "Stamina" ) || cache.Receive( Guid.NewGuid(), packet ) || cache.Contains( ticket ) ) failures.Add( "Leaked a private key or accepted a stale lease." );
		cache.Receive( version, packet );
		if ( cache.Value( ticket, "speed", true ) != "" || cache.Value( ticket, "health", true ) != "" || cache.Value( ticket, "role", true ) != "player"
			|| cache.Value( ticket, "one:role", true ) != "builder" || cache.Value( ticket, "two:role", true ) != "guard" ) failures.Add( "Missing data fabricated or namespaces collided." );
		view.Project( ticket, row );
		if ( view.Packet() is not null ) failures.Add( "Repeated an unchanged sample." );
		one.Publish( id, "role", SBDataValue.Text( "" ), "", 1 );
		two.Disconnect( id );
		row.Clear();
		one.Project( id, row );
		two.Project( id, row );
		row.Set( "role", "player" );
		view.Project( ticket, row );
		packet = view.Packet();
		if ( packet.Contains( "player" ) || !cache.Receive( version, packet ) || cache.Value( ticket, "one:role", true ) != "" || cache.Value( ticket, "two:role", true ) != "" ) failures.Add( "Clear or disconnect did not withdraw the last values." );
		if ( cache.Value( ticket, "role", false ) != "" ) failures.Add( "Local vanish recheck failed." );
		view.Prune( new HashSet<string>() );
		packet = view.Packet();
		if ( packet.Contains( "player" ) || !cache.Receive( version, packet ) || cache.Contains( ticket ) ) failures.Add( "Vanished subject left a stale cache row." );
		view.Prune( new HashSet<string>() );
		view.Project( ticket, row );
		if ( view.Packet() is not null ) failures.Add( "Vanished subject caused repeated traffic." );
		view.Prune( new HashSet<string> { ticket } );
		for ( var part = 0; part < 4; part++ )
		{
			var changing = new string( 'v', 127 ) + part;
			for ( var i = 0; i < 64; i++ ) row.Set( "module:k" + i, changing );
			var done = view.Project( ticket, row );
			packet = view.Packet();
			if ( packet is null || packet.Length > SBPublicView.Size || !cache.Receive( version, packet ) ) failures.Add( "Invalid delta at the packet boundary." );
			if ( done ) break;
		}
		if ( cache.Value( ticket, "module:k63", true ).Length != 128 ) failures.Add( "A split snapshot lost its tail." );
		for ( int i = 0; i < 4; i++ )
		{
			var done = view.Project( ticket, row );
			packet = view.Packet();
			if ( packet is not null ) cache.Receive( version, packet );
			if ( done ) break;
		}
		if ( cache.Value( ticket, "module:k0", true ) != row.Values["module:k0"] ) failures.Add( "A resumed snapshot permanently skipped its changing prefix." );
	}

	static void Slots( List<string> failures )
	{
		var version = Guid.NewGuid();
		var cache = new SBPublicCache( version );
		var view = new SBPublicView { Allowed = key => key == Gate };
		var a = Guid.NewGuid().ToString();
		var b = Guid.NewGuid().ToString();
		var row = new SBPublicRow();
		row.Set( "prefix", "" );
		row.Set( "clinic:reading", "5.25", Gate );
		row.Number( SBPublicRow.Health, 0 );
		view.Prune( new HashSet<string> { a } );
		view.Project( a, row );
		if ( !cache.Receive( version, view.Packet() ) ) failures.Add( "Missing initial cells." );
		var cells = new SBPublicCell[] { cache.Cell( a, "health" ), cache.Cell( a, "prefix" ), cache.Cell( a, "clinic:reading" ) };
		if ( !cells[0].Numeric || cells[0].Number != 0 || cells[0].Text != "0" || !cells[1].Available || cells[1].Numeric || cells[1].Text != ""
			|| !cells[2].Numeric || cells[2].Number != 5.25 || cache.Cell( a, "unknown" ) is not null ) failures.Add( "Zero, unavailable, empty and fractional values got conflated." );
		var delayed = cache.Bind( a, "reserve" );
		if ( delayed is null || delayed.Available ) failures.Add( "An unavailable input cannot be bound." );
		row.Number( SBPublicRow.Reserve, 8 );
		view.Project( a, row );
		if ( !cache.Receive( version, view.Packet() ) || !delayed.Numeric || delayed.Number != 8 ) failures.Add( "Late sample missed the bound input." );
		var first = cells[0].Revision;
		row.Number( SBPublicRow.Health, 0.1 );
		view.Project( a, row );
		if ( view.Packet() is not null || cells[0].Revision != first ) failures.Add( "Sub-display jitter invalidated a binding." );
		row.Number( SBPublicRow.Health, 1.6 );
		view.Project( a, row );
		var untouched = cells[1].Revision + cells[2].Revision;
		if ( !cache.Receive( version, view.Packet() ) || cells[1].Revision + cells[2].Revision != untouched || cache.Cell( a, "health" ) != cells[0]
			|| cells[0].Number != 2 || cells[0].Revision != first + 1 ) failures.Add( "A changing number did not update the bound cell exactly once." );
		var withdrawal = cache.Withdrawal;
		view.Allowed = key => false;
		if ( !view.Revoke() || !cache.Receive( version, view.Packet() ) || cache.Withdrawal == withdrawal || cells[2].Available
			|| cells[2].Text != "" || cells[2].Number != 0 || !cells[0].Available ) failures.Add( "Permission loss did not clear a retained binding before resampling." );
		view.Prune( new HashSet<string> { b } );
		row.Number( SBPublicRow.Health, 71 );
		view.Project( b, row );
		if ( !cache.Receive( version, view.Packet() ) || cells[0].Available || cells[1].Available || cells[0].Number != 0 || cache.Contains( a )
			|| cache.Cell( b, "health" ).Number != 71 || cache.Cell( b, "health" ) == cells[0] ) failures.Add( "Reused wire slot exposed the previous or next subject." );
		var current = cache.Cell( b, "health" );
		cache.Drop( b );
		row.Number( SBPublicRow.Health, 96 );
		view.Project( b, row );
		if ( !cache.Receive( version, view.Packet() ) || cache.Contains( b ) || current.Available || current.Number != 0 ) failures.Add( "In-flight data resurrected a locally vanished player." );
		view.Prune( new HashSet<string>() );
		cache.Receive( version, view.Packet() );
		view.Prune( new HashSet<string> { b } );
		view.Project( b, row );
		cache.Receive( version, view.Packet() );
		current = cache.Cell( b, "health" );
		if ( !cache.Receive( version, "" ) || current.Available || cache.Contains( b ) ) failures.Add( "Revoked lease retained values." );
	}

	static void Packet( List<string> failures )
	{
		var subjects = new SBPublicFixture( 31 );
		var version = Guid.NewGuid();
		var cache = new SBPublicCache( version );
		var view = new SBPublicView();
		view.Prune( subjects.Visible );
		subjects.Change( 1, true );
		if ( !subjects.Project( view ) || !cache.Receive( version, view.Packet() ) ) failures.Add( "Cannot mount 31 stand-ins." );
		var health = cache.Cell( subjects.Tickets[30], "health" );
		var name = cache.Cell( subjects.Tickets[30], "name" );
		var armor = cache.Cell( subjects.Tickets[0], "armor" );
		var prior = name.Text;
		subjects.Change( 2, true );
		if ( !subjects.Project( view ) || !cache.Receive( version, view.Packet() ) || name.Text == prior || health.Number != 32
			|| armor.Number != 2 ) failures.Add( "Animated subjects did not update over the normal transport." );
		subjects.Change( 3, false );
		subjects.Project( view );
		var packet = view.Packet();
		if ( packet.Length > 31 * 5 || !cache.Receive( version, packet ) || armor.Number != 2 || cache.Cell( subjects.Tickets[0], "health" ).Number != 3 || health.Number != 33 ) failures.Add( "Hot update retransmitted cold fields or lost a change." );
		subjects = new SBPublicFixture( 63 );
		cache = new SBPublicCache( version );
		view = new SBPublicView();
		view.Prune( subjects.Visible );
		for ( int tick = 1; tick <= 4; tick++ )
		{
			subjects.Change( tick, true );
			var complete = subjects.Project( view );
			packet = view.Packet();
			if ( !cache.Receive( version, packet ) || tick == 4 && (!complete || cache.Cell( subjects.Tickets[0], "health" ).Number != 4
				|| cache.Cell( subjects.Tickets[62], "ammo" ).Number != 4) ) failures.Add( "A full 63-subject animation could not catch up." );
		}
	}

	static void Roles( List<string> failures )
	{
		var ranks = new SuperuserRanks( 0 );
		ranks.AddGroup( new SuperuserGroup( "player", 0 ) );
		ranks.AddGroup( new SuperuserGroup( "builder", 10 ).Inherit( "player" ) );
		ranks.AddGroup( new SuperuserGroup( "vip", 5 ).Inherit( "player" ) );
		ranks.AddGroup( new SuperuserGroup( "architect", 20 ).Inherit( "builder" ) );
		ranks.AddUser( new SuperuserRankUser( Player ).Join( "vip" ).Join( "architect" ) );
		var resolver = new SuperuserRankResolver( ranks, new SuperuserOwners(), SuperuserPermissions.All(), false );
		if ( SBPublicRow.Roles( resolver, ranks, Player ) != "architect,vip,builder,player" ) failures.Add( "Lost a secondary rank or inherited a shared ancestor twice." );
	}

	public static List<string> Run()
	{
		var failures = Script();
		Limits( failures );
		Delivery( failures );
		Slots( failures );
		Packet( failures );
		Roles( failures );
		foreach ( var args in new string[] { "\"Runner\",\"PrivateToken\"", "\"Runner\",\"Connection\"", "\"Runner\",p.name" } )
		{
			var rejected = false;
			try { SBCompiler.Compile( "module \"clinic\" {} on(\"join\")(p){stats.expose(" + args + ")}" ); }
			catch ( Exception error ) { rejected = error.Message.Contains( "literal public" ); }
			if ( !rejected ) failures.Add( "Unsafe or computed field was not rejected: " + args );
		}
		return failures;
	}
}
