using static SBDataValue;
using static SuperuserArgumentParser;

// Synthetic inputs at the engine boundary only. Use the shipped VM, rings, spatial
// index, archive codec and client draw dispatcher without a game or live players.
sealed class TraceHost : SBHost
{
	public static readonly SBValue Subject = new( "player", "76561198000000123" );
	public static readonly SBValue Nearby = new( "player", "76561198000000456" );
	public static readonly SBValue Far = new( "player", "76561198000000789" );
	readonly SBBuffers buffers = new( true );
	readonly ILookup<string, SBHandler> events;
	readonly SBProgram program;
	string permission;
	public readonly Dictionary<string, SBValue> Settings;
	public readonly List<SBArchiveSnapshot> Saved = new();
	public readonly List<string> Rejections = new();
	public int Calls, PeakCalls, PeakSteps;
	public long Epoch = 1730000000;
	public SuperuserMemoryStore Store = new();
	public SBArchiveBook Book;
	public string Model = "models/citizen/citizen.vmdl";
	public double Now;
	public string Prop = "", Weapon = "", DamageTag = "";
	public bool Sparse;
	public string Map = "local.flatgrass";
	public string MapKey = new string( 'b', 64 );
	public int Ping = 48;
	public SBPreviewRun Viewer;
	public TraceHost( SBProgram module )
	{
		program = module;
		Book = new SBArchiveBook( Store, module.Id, false, Epoch );
		events = module.Events.ToLookup( e => e.Name );
		Settings = module.Settings.ToDictionary( s => s.Name, s => new SBValue( s.Type, s.Default ) );
		Event( "start" );
	}

	public void Event( string name, params SBValue[] args )
	{
		if ( !events.Contains( name ) ) throw new Exception( "No handler for " + name );
		foreach ( var handler in events[name] ) Run( handler, args );
	}
	public void Command( string name, params SBValue[] args ) => Run( program.Commands.Single( c => c.Name == name ), args );
	void Run( SBHandler handler, SBValue[] args )
	{
		var locals = new Dictionary<string, SBValue>();
		permission = handler.Perm;
		if ( permission != "" ) locals["caller"] = Far;
		for ( int i = 0; i < handler.Args.Count; i++ ) locals[handler.Args[i].Name] = args[i];
		Calls = 0;
		var vm = new SBVm();
		vm.Execute( handler, locals, this );
		PeakSteps = Math.Max( PeakSteps, vm.Used );
		PeakCalls = Math.Max( PeakCalls, Calls );
	}
	public void Pose( double at, SBValue player )
	{
		Now = at;
		Event( "motion.sample", player, Number( at ) );
	}
	public void Tick( double at )
	{
		Now = at;
		Event( "motion.tick", Number( at ) );
	}
	public void Flag( double vl, string check )
	{
		var row = Text( "" );
		foreach ( var field in new[] { Text( "e42" ), Text( Subject.Text ), Number( vl ), Text( check ), Number( Now ), Text( "medium" ) } )
			row = SBDataText.Call( "text.pack", [row, field] );
		Event( "hook:basicanticheat@" + program.Imports["basicanticheat"] + "/flag", row );
	}
	public SBPreviewRun Open( SBArchiveEntry entry, double? offset = null )
	{
		Viewer = null;
		if ( offset.HasValue ) Command( "jumpclip", Text( entry.Id ), Number( offset.Value ) );
		else Command( "playclip", Text( entry.Id ) );
		return Viewer;
	}

	static string Pack( params string[] parts )
	{
		var row = Text( "" );
		foreach ( var part in parts ) row = SBDataText.Call( "text.pack", [row, Text( part )] );
		return row.Text;
	}

	SBValue Archive( List<SBValue> args )
	{
		var entry = Book.Rows.FirstOrDefault( e => e.Id == args[0].Text && Book.Current( e, Epoch ) );
		if ( entry is null ) return Bool( false );
		var offset = args.Count > 1 ? ReadNumber( args[1].Text ) : 0;
		var cue = args.Count > 2 ? args[2].Text : "";
		var text = SBArchiveWire.Encode( program.Id, permission, program.PreviewSource, entry, Book.Payload( entry, Epoch ), offset, cue );
		if ( text is null ) return Bool( false );
		var wire = SBArchiveWire.Decode( text );
		Viewer = new SBPreviewRun( wire.Program, wire.Snapshot );
		return Bool( true );
	}

	SBValue Save( List<SBValue> args )
	{
		string Optional( int i ) => i < args.Count ? args[i].Text : "";
		var id = Book.Save( Epoch, buffers, args[0].Text, args[1].Text, args[2].Text, ReadNumber( args[3].Text ), ReadNumber( args[4].Text ),
			args[5].Text, Optional( 6 ), Optional( 7 ), Optional( 8 ), Optional( 9 ) );
		var entry = Book.Rows.Single( r => r.Id == id );
		Saved.Add( SBArchiveSnapshot.Decode( entry, Book.Payload( entry, Epoch ) ) );
		return Text( id );
	}
	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		Calls++;
		if ( name.StartsWith( "settings." ) ) return Settings[name[9..]];
		if ( name.StartsWith( "buffer." ) ) return buffers.Call( name, args, Now );
		if ( name.StartsWith( "math." ) ) return SBMath.Call( name, args );
		if ( name.StartsWith( "space." ) ) return SBSpaceValues.Call( name, args );
		if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
		string Key() => args[1].Text;
		string Point( double z, double offset = 0 ) => SBGeometry.Point( (Now - 30) * 100 + offset, 0, z );
		switch ( name )
		{
			case "server.clock": return Number( Now );
			case "server.map": case "game.map": return Text( Map );
			case "game.mapKey": return Text( MapKey );
			case "metrics.ping": return Int( Ping );
			case "player.rank": return Text( "moderator" );
			case "ranks.color": return Text( args[0].Text == "moderator" ? "#92cbd8" : "" );
			case "player.id": return Text( Handle( args[0] ) );
			case "player.name": return Text( args[0] == Subject ? "Runner" : "Witness" );
			case "motion.finite": case "motion.grounded": return Bool( !Sparse );
			case "motion.crouched": return Bool( Now > 30 );
			case "motion.read": return Text( Key() == "mode" && !Sparse ? "walk" : "" );
			case "motion.eye": return Text( Point( 60 ) );
			case "motion.velocity": return Text( Sparse ? "" : "100,0,0" );
			case "motion.pitch": return Number( 0 );
			case "motion.yaw": return Number( Now <= 30 ? 179 : -179 );
			case "observe.read": return Text( Key() switch {
				"position" => Point( 0, args[0] == Far ? 5000 : args[0] == Nearby ? 100 : 0 ),
				"rotation" => "0,45,0", "body" => "body", "appearance" => Model,
				"scaleRaw" => "1.234567,1.234567,1.234567",
				_ when Sparse => "",
				"outfit" => "models/hat.vmdl;models/shirt.vmdl", "graph" => "animations/player.ag", "facing" => Now <= 30 ? "170" : "-170",
				"animation" => Now > 30 ? "duck=1;holdtype:pistol" : "holdtype:pistol",
				"weapon" => Weapon, "weaponHold" => "pistol", "weaponVisual" => Weapon == "" ? "" : Pack( "1,2,3", "0,90,0", "", "1,1,1", "models/gun.vmdl", "", "hold_R" ),
				"beam" => Prop == "" ? "false" : "true", "held" => Prop, "beamStart" => Point( 51 ), "contact" => Point( 40, 30 ),
				_ => throw new Exception( Key() ) } );
			case "motion.path": return Text( "" );
			case "sight.survey": return Int( 1 );
			case "sight.outline": return Text( "0,0,0,48,2,0;0;0;0;0" );
			case "observe.scan": return Int( Sparse || Prop == "" ? 0 : 1 );
			case "observe.at": return Text( Prop );
			case "observe.entity": return Text( Key() switch {
				"position" or "modelPosition" => args[0].Text == "shell" ? Point( 100 - 50 * (Now - 30) ) : Point( 40, 30 ),
				"visual" => Pack( Point( 40, 30 ), Now <= 30 ? "10,170,25" : "40,-160,-5", "", "2,2,2", "models/box.vmdl", "", Format( Now ) ),
				"prop" => Prop == "" ? "false" : "true", "mins" => "5,10,0", "maxs" => "25,28,60", _ => throw new Exception( Key() ) } );
			case "combat.read": return Text( Weapon );
			case "combat.tag": return Bool( DamageTag == args[0].Text );
			case "combat.hit": return Text( args[0].Text switch { "weapon" => Prop, "origin" => "0,0,60", "position" => "100,0,60", "victim" => "body", _ => "" } );
			case "observe.detail": return Text( args[0].Text switch { "eye" => "0,0,64", "angles" => "0,90,0", "damage" => "45", "mins" => "5,10,0", "maxs" => "25,28,60", _ => throw new Exception() } );
			case "command.reject": Rejections.Add( args[0].Text ); return null;
			case "timers.every": return null;
			case "archive.limit": return Bool( Book.Limit( Epoch, ReadInteger( args[0].Text ), ReadInteger( args[1].Text ), ReadInteger( args[2].Text ) ) );
			case "archive.purge": return Int( Book.Purge( Epoch ) );
			case "archive.delete": return Bool( Book.Delete( Book.Rows.Single( r => r.Id == args[0].Text ), Epoch ) );
			case "archive.save": return Save( args );
			case "archive.open": return Archive( args );
			default: return base.Call( name, args, named );
		}
	}
}
