public static class SBFollowTests
{
	public static List<string> Script()
	{
		var failures = new List<string>();
		var source = "module \"followprobe\" {} gui.surface(\"plate\",layer:\"nameplate\",width:1,height:1) gui.replaces(\"nameplates\",surface:\"plate\") "
			+ "on(\"gui.render\")(s){gui.follow(\"CheSt\",x:-600,y:700,z:12,near:-1,far:9000,fadeIn:9999,fadeOut:-3,seconds:6,"
			+ "walls:true,aim:true,self:true,first:true,spectating:true,limit:80,scale:10000,minimum:0,maximum:10,fixed:true,margin:4000,offscreen:true) "
			+ "gui.text(gui.project(\"distance\")+\":\"+gui.project(\"aimed\")+\":\"+gui.project(\"clear\"),\"\",\"info\")}";
		var program = SBCompiler.Compile( SBCompiler.Compile( source ).GuiSource );
		var run = new SBGuiRun( program, program.Gui.Surfaces["plate"], new SBGuiState(), new SBGuiReadout() );
		run.Render( 1 );
		var o = run.Follow;
		if ( o.Point != "chest" || o.X != -512f || o.Y != 512f || o.Z != 12f || o.Near != 0f || o.Far != 8192f || o.FadeIn != 8192f || o.FadeOut != 0f
			|| o.Seconds != 5f || o.Limit != 64 || o.Margin != 2048f || o.Scale != 8192f || o.Minimum != 0.1f || o.MaximumScale != 4f
			|| !o.Walls || !o.Self || !o.First || !o.Spectating || !o.Aim || !o.Fixed || !o.Offscreen ) failures.Add( "Follow options were lost or not clamped by the display VM." );
		if ( run.Tree.Nodes["info"].Text != "::" ) failures.Add( "A detached surface received a projection." );
		var p = new SBFollowProjection();
		p.Locate( 290f, 30f, 800f, 600f, 240f, true, false, o );
		p.Sight( true, 0, 1 );
		run.Projection = key => p.Read( key );
		run.Dirty = true;
		run.Render( 2 );
		if ( run.Tree.Nodes["info"].Text != "240:false:true" ) failures.Add( "gui.project did not read the current follow point." );
		p.Keep( true, true, true );
		run.Dirty = true;
		run.Render( 3 );
		if ( run.Tree.Nodes["info"].Text != "::" ) failures.Add( "The display VM could still read a vanished subject." );
		return failures;
	}

	static void Distance( List<string> failures )
	{
		var args = new List<SBValue> { SBDataValue.Text( "unsupported" ) };
		var o = SBFollowOptions.Read( args, null );
		if ( o.Point != "head" || o.Opacity( 225f ) != 1f || o.Opacity( 262.5f ) != 0.5f || o.Opacity( 300f ) != 0f || o.Opacity( 301f ) != 0f
			|| MathF.Abs( o.Advance( 0f, 1f, 0.05f ) - 0.3f ) > 0.0001f || o.Advance( 1f, 0.8f, 0.1f ) != 0.8f || o.Scaling( 1f ) != 1f )
			failures.Add( "Legacy final-quarter attenuation or six-per-second fade changed." );
		if ( o.Allows( true, false, false, false ) || o.Allows( false, false, true, true ) || !o.Allows( false, true, false, false ) )
			failures.Add( "Self or spectator visibility leaked to the default view." );
		o.Self = true;
		o.Aim = true;
		if ( o.Allows( true, true, false, true ) || o.Allows( false, false, false, false ) || !o.Allows( true, false, false, true ) )
			failures.Add( "First-person and aim permissions were not independent." );
		o = SBFollowOptions.Read( args, new Dictionary<string, SBValue> { ["near"] = SBDataValue.Int( 60 ), ["far"] = SBDataValue.Int( 120 ),
			["fadeIn"] = SBDataValue.Int( 20 ), ["fadeOut"] = SBDataValue.Int( 10 ), ["seconds"] = SBDataValue.Int( -1 ), ["limit"] = SBDataValue.Int( 0 ),
			["scale"] = SBDataValue.Int( 100 ), ["minimum"] = SBDataValue.Number( 0.5 ), ["maximum"] = SBDataValue.Int( 2 ) } );
		if ( o.Opacity( 59f ) != 0f || o.Opacity( 70f ) != 0.5f || o.Opacity( 90f ) != 1f || o.Opacity( 115f ) != 0.5f || o.Opacity( 121f ) != 0f
			|| o.Scaling( 0f ) != 2f || o.Scaling( 100f ) != 1f || o.Scaling( 500f ) != 0.5f || o.Advance( 1f, 0f, 0f ) != 0f || o.Limit != 1 )
			failures.Add( "Distance clipping, instant transition or scale limits failed." );
	}

	static void Selection( List<string> failures )
	{
		if ( SBFollowSelection.ScreenLayer( true ) != 50 || SBFollowSelection.ScreenLayer( false ) != 118 )
			failures.Add( "Followed surfaces crossed the game HUD, or the ordinary module layer moved with them." );
		var list = new SBFollowSelection();
		for ( int i = 255; i >= 0; i-- ) list.Offer( i, i, 1, 32 );
		list.Finish();
		if ( list.Count != 32 ) failures.Add( "The module cap was not enforced." );
		for ( int i = 0; i < list.Count; i++ ) if ( list.Index[i] != i ) failures.Add( "Did not keep the nearest players." );
		list.Begin();
		list.Offer( 3, 30f, 1, 2 );
		list.Offer( 2, 20f, 2, 1 );
		list.Offer( 1, 15f, 1, 2 );
		list.Offer( 0, 5f, 1, 1 );
		list.Offer( 4, 40f, 2, 1 );
		list.Finish();
		if ( list.Count != 3 || list.Index[0] != 0 || list.Index[1] != 1 || list.Index[2] != 2 ) failures.Add( "A displaced subject bypassed its surface limit." );
		if ( !list.Due( 0, true, true ) || list.Due( 0.1, false, true ) || !list.Due( 0.21, false, false )
			|| list.Due( 0.5, false, false ) || !list.Due( 0.51, true, false ) || !list.Due( 0.52, true, false ) )
			failures.Add( "Movement was not coalesced, or a range change waited for the next sort." );
		list.Begin();
		list.Offer( 0, 140f, 1, 64 );
		list.Offer( 1, 70f, 1, 64 );
		list.Finish();
		var depth = new int[2];
		for ( int i = 0; i < list.Count; i++ ) depth[list.Index[i]] = SBFollowSelection.Depth( i );
		if ( depth[1] <= depth[0] ) failures.Add( "The nearer label did not draw over a farther one." );
		list.Begin();
		list.Offer( 0, 35f, 1, 64 );
		list.Offer( 1, 70f, 1, 64 );
		list.Finish();
		for ( int i = 0; i < list.Count; i++ ) depth[list.Index[i]] = SBFollowSelection.Depth( i );
		if ( depth[0] <= depth[1] ) failures.Add( "Overtaking left the previous label on top." );
	}

	static void Sight( List<string> failures )
	{
		var o = new SBFollowOptions { Scale = 200f };
		var p = new SBFollowProjection();
		if ( p.Locate( 800f, 400f, 800f, 600f, 100f, true, true, o ) || p.Locate( 10f, 10f, 800f, 600f, 100f, false, true, o ) )
			failures.Add( "Offscreen or behind the camera was drawable." );
		p.Locate( 10f, 20f, 800f, 600f, 100f, true, true, o );
		if ( p.Read( "x" ) != "10" || p.Read( "y" ) != "20" || p.Read( "width" ) != "800" || p.Read( "height" ) != "600" || p.Read( "scale" ) != "2"
			|| p.Read( "aimed" ) != "true" || p.Read( "clear" ) != "" || p.Read( "unknown" ) != "" || p.Step( o, true, 1f ) ) failures.Add( "Projection or first wall check failed." );
		if ( !p.Wants( false, false, 0 ) ) failures.Add( "The first sight check was deferred behind a stagger turn." );
		p.Sight( true, 0, 1 );
		if ( !p.Step( o, true, 1f ) || p.Wants( false, false, 0 ) ) failures.Add( "Trace staggering failed." );
		if ( p.Wants( true, false, 0.01 ) ) failures.Add( "A fresh result displaced a new entrant." );
		for ( int i = 0; i < 10; i++ ) if ( p.Wants( true, true, 0.08 ) ) failures.Add( "A stationary trace was not reused." );
		if ( !p.Wants( true, true, 0.08 ) ) failures.Add( "A stationary trace never expired." );
		p.Sight( false, 0.1, 3 );
		if ( p.Step( o, true, 0.001f ) || p.Alpha != 0f || p.Read( "clear" ) != "false" ) failures.Add( "Wall occlusion faded rather than hiding immediately." );
		o.Walls = true;
		if ( !p.Step( o, true, 1f ) ) failures.Add( "An explicit through-wall placement was hidden." );
		for ( int i = 0; i < 3; i++ )
		{
			p.Locate( 5f, 20f, 800f, 600f, 100f, true, true, o );
			p.Sight( true, 0, 1 );
			p.Step( o, true, 1f );
			if ( p.Keep( i != 0, i != 1, i == 2 ) || p.Traced || p.Step( o, true, 1f ) || p.Wants( true, false, 0 ) ) failures.Add( "A lost or vanished subject kept its trace or opacity." );
			foreach ( var key in "x y width height distance scale clear aimed".Split( ' ' ) ) if ( p.Read( key ) != "" ) failures.Add( "Stale projection leaked: " + key );
		}
	}

	static void Edges( List<string> failures )
	{
		var o = new SBFollowOptions { Point = "left", X = 12f, Y = 3f };
		o.Offset( 0f, 1f, 2f, out var x, out var y );
		if ( x != 12f || y != 35f ) failures.Add( "The enlarged player's side and offset came apart." );
		o.Offset( -1f, 0f, 2f, out x, out y );
		if ( x != -35f || y != 12f ) failures.Add( "Sideways and forward did not turn with the player's yaw." );
		o.Point = "right";
		o.Offset( 0f, -1f, 0.5f, out x, out y );
		if ( x != -12f || y != 5f ) failures.Add( "Right side did not shrink or turn with the player." );
		var o2 = new SBFollowOptions();
		var body = new SBFollowProjection();
		body.Locate( 120f, 50f, 800f, 600f, 90f, true, true, o2 );
		body.Sight( true, 0, 1 );
		if ( !body.Step( o2, true, 1f ) || body.Keep( true, false, false ) || body.Alpha > 0 || body.Read( "x" ) != "" )
			failures.Add( "A dead body stayed visible with a connected owner." );
		body.Locate( 220f, 50f, 800f, 600f, 120f, true, false, o2 );
		if ( body.Step( o2, true, 1f ) ) failures.Add( "A respawn inherited the previous body's clear result." );
		body.Sight( true, 0.1, 2 );
		if ( !body.Step( o2, true, 1f ) || body.X != 220f || body.Aimed ) failures.Add( "The new pawn did not acquire its own placement." );
		var subject = SBFollowOptions.Subject( null, Guid.Empty );
		if ( subject == "" || SuperuserSteamId.IsValid( subject ) || SBFollowOptions.Subject( "76561198000000001", Guid.Empty ) != "76561198000000001" )
			failures.Add( "A connection without a Steam account disappeared or acquired an avatar." );
		var p = new SBFollowProjection();
		o.Margin = 389f;
		if ( !p.Locate( -130f, 60f, 800f, 600f, 100f, true, false, o ) || p.X != -130f
			|| p.Locate( -390f, 60f, 800f, 600f, 100f, true, false, o ) || p.Locate( -90f, 60f, 800f, 600f, 100f, false, false, o ) )
			failures.Add( "A partially visible callout was clipped at the attachment point or drawn behind the camera." );
		o.Offscreen = true;
		p.Locate( 50f, 60f, 800f, 600f, 100f, true, false, o );
		p.Sight( true, 0, 1 );
		p.Step( o, true, 1f );
		if ( !p.Locate( -3200f, 60f, 800f, 600f, 100f, true, false, o ) || !p.Step( o, true, 0f ) || p.Read( "x" ) != "-3200"
			|| !p.Locate( 7500f, -4000f, 800f, 600f, 100f, true, false, o ) || !p.Clear || p.Alpha != 1f
			|| p.Locate( 7500f, 60f, 800f, 600f, 301f, true, false, o ) || p.Locate( 7500f, 60f, 800f, 600f, 100f, false, false, o )
			|| p.Locate( float.NaN, 60f, 800f, 600f, 100f, true, false, o ) || p.Read( "x" ) != "" )
			failures.Add( "An in-front attachment blinked at the edge, or bypassed distance/camera guards." );
	}

	public static List<string> Run()
	{
		var failures = Script();
		Distance( failures );
		Edges( failures );
		Selection( failures );
		Sight( failures );
		return failures;
	}
}
