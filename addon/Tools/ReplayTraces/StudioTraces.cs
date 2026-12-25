using static SBDataValue;
using static TraceHost;

static class StudioTraces
{
	static void Check( bool ok, string message )
	{
		if ( !ok ) throw new Exception( message );
	}

	public static void Timeline( TraceHost host )
	{
		var flag = host.Saved[0].Entry;
		var push = host.Saved[1].Entry;
		var reopened = new SBArchiveBook( host.Store, "replaysystem", false, host.Epoch );
		var entry = reopened.Rows.Single( e => e.Id == flag.Id );
		Check( entry.Group == "Anticheat" && push.Group == "Prop-Push" && entry.Fields.SequenceEqual( new[] { host.Map, "99", "48 ms" } ), "Index lost map, peak VL, trigger ping or group" );
		var events = SBArchiveSnapshot.Events( entry, reopened.Payload( entry, host.Epoch ), "", "cue" );
		var row = events.Single( r => r["label"].GetValue<string>() == "Head · 45 dmg · 100 u" );
		Check( row["tone"].GetValue<string>() == "danger" && events.Count( e => e["label"].GetValue<string>() == flag.Badge ) == 1, "Incorrect headshot tone or duplicated flag cue" );
		host.Command( "watchlinked", Text( flag.Id ) );
		var linked = host.Viewer;
		Check( linked is not null && linked.Frame( 0, "", 0 ) && linked.Draws.Single( d => d.Name == "preview.scrub" ).Number( 1 ) == 30,
			"Linked recording opened at the start or end instead of the trigger" );
		linked.Close();
		var offset = row["offset"].GetValue<double>();
		var view = host.Open( flag, offset );
		Check( view.Frame( 0.2, "", 0 ) && view.Draws.Single( d => d.Name == "preview.scrub" ).Number( 1 ) == 30 && view.Draws.Any( d => d.Name == "preview.ring" ), "Event jump missed the recorded hit" );
		foreach ( var (label, tone) in new[] { ("Head · 45 dmg · 100 u", "danger"), ("Limb · 45 dmg · 100 u", "warning"), ("Tool: paint", "cyan"), ("Prop push", "cyan"), (flag.Badge, "danger") } )
			Check( view.Draws.Any( d => d.Name == "preview.mark" && d.Number( 0 ) == 30 && d.Text( 1 ) == tone && d.Text( 2 ) == label + " · 00:12.0" ), "Missing marker or wrong tooltip for " + label );
		view.Close();
		Check( host.Open( flag, -1 ) is null && host.Rejections.Count == 1, "Negative jump opened a clip" );
		view = host.Open( flag, 500 );
		Check( view.Frame( 0, "", 0 ) && view.Draws.Single( d => d.Name == "preview.scrub" ).Number( 1 ) == flag.End, "Jump escaped the stored interval" );
		view.Close();
		Console.WriteLine( "Saved index, trigger vs peak VL, exact linked and inspector jumps, marker labels, colors and transport bounds passed." );
	}

	public static void SparseFrames( SBProgram module )
	{
		var host = new TraceHost( module ) { Weapon = "pistol", Map = "", MapKey = "" };
		host.Pose( 22, Far );
		host.Pose( 24.375, Far );
		host.Command( "recordme" );
		host.Pose( 24.42, Nearby );
		host.Weapon = "crossbow";
		host.Pose( 24.531, Far );
		host.Pose( 27.7, Far );
		host.Tick( 30.4 );
		var clip = host.Saved.Single().Entry;
		Check( clip.Target == Far.Text && clip.Group == "Manual" && clip.Fields[0] == "" && clip.Fields[1] == "", "Self recording lost the caller or invented metadata" );
		var view = host.Open( clip );
		void At( double expected, string key = "", string action = "", double value = 0 )
		{
			if ( key != "" ) view.Press( key );
			Check( view.Frame( 0.1, action, value ) && view.Draws.Single( d => d.Name == "preview.scrub" ).Number( 1 ) == expected, $"Wrong step or boundary at {expected}" );
		}
		At( 22 ); At( 22, "left" ); At( 24.375, "right" ); At( 24.375 );
		Check( view.Draws.Single( d => d.Name == "preview.card" ).Text( 6 ).Contains( "pistol" ), "Weapon changed before its sample" );
		At( 24.531, action: "next" );
		Check( view.Draws.Single( d => d.Name == "preview.card" ).Text( 6 ).Contains( "crossbow" ), "Weapon label did not follow the pose" );
		At( 24.375, action: "prev" ); At( 24.5, action: "seek", value: 24.5 ); At( 24.375, "left" );
		At( 24.531, "right" ); At( 27.7, "right" ); At( 27.7, "right" ); At( clip.End, action: "ahead" );
		At( 27.7, "left" ); At( 22, action: "seek", value: -1 ); At( 22, action: "back" );
		view.Close();
		Console.WriteLine( "Self-record, unknown fields, weapon changes, irregular subject-frame stepping and clamping passed." );
	}

	public static void Dense( SBProgram module )
	{
		var host = new TraceHost( module ) { Map = "", Weapon = "pistol" };
		var subject = "a" + Subject.Text + ":";
		for ( int i = 0; i <= 12; i++ )
		{
			host.Prop = "crate" + i;
			host.Pose( 18 + i, Subject );
			if ( i == 12 ) host.Pose( 30, Nearby );
		}
		host.Flag( 8.2, "speed" );
		host.Event( "observe.push", Subject, Text( host.Prop ) );
		host.Settings["flags"] = Bool( false );
		for ( int i = 0; i < 60; i++ )
		{
			host.Now = 30 + i / 10.0;
			host.Event( "observe.trace", Subject, Text( "0,0,60" ), Text( "100,0,60" ), Text( "body" ) );
		}
		host.Now = 36;
		host.Flag( 11, "rapid" );
		host.Now = 36.01;
		host.Flag( 300, "rapid" );
		host.Tick( 36.1 );
		host.Tick( 36.2 );
		var clip = host.Saved.First();
		Check( host.Saved.Count == 2 && clip.Entry.Fields[1] == "11", "Late signals polluted peak VL or a second trigger was dropped" );
		Check( clip.Stream( "hud" + Nearby.Text ) is null && clip.Stream( subject + "shots" ).Count == 60, "Bystander metadata escaped or subject traces lost" );
		var events = SBArchiveSnapshot.Events( clip.Entry, host.Book.Payload( clip.Entry, host.Epoch ), "", "cue" );
		var offsets = events.Select( e => e["offset"].GetValue<double>() ).ToArray();
		Check( offsets.SequenceEqual( offsets.Order() ) && offsets[^1] == 18 && events.Count( e => e["tone"].GetValue<string>() == "warning" ) == 60,
			"Missing clip events or wrong time order" );
		var view = host.Open( clip.Entry );
		foreach ( double at in new[] { 18, 35.8, 25 } )
		{
			Check( view.Frame( 0, "seek", at ), "Dense seek closed viewer" );
			var hits = view.Draws.Where( draw => draw.Name == "preview.mark" && draw.Text( 1 ) == "warning" ).ToArray();
			Check( hits.Length == 60 && hits[0].Number( 0 ) == 30 && hits[^1].Number( 0 ) == 35.9, "Dense timeline lost or moved markers while scrubbing" );
		}
		view.Close();
		Console.WriteLine( $"Dense timeline, post-roll VL boundary and subject-only HUD passed. Peak handler {host.PeakSteps} steps / {host.PeakCalls} calls." );
	}

	// Write the original 12-field pose and numeric cue, without any studio index extensions.
	public static void Legacy( SBProgram module )
	{
		var host = new TraceHost( module );
		var rings = new SBBuffers( true );
		var actor = "a" + Subject.Text + ":";
		void Row( string key, double time, params string[] values )
		{
			var row = Text( "" );
			foreach ( var field in values ) row = SBDataText.Call( "text.pack", [row, Text( field )] );
			rings.Call( "buffer.push", [Text( actor + key ), Int( 128 ), row], time );
		}
		Row( "pose", 30, "0,0,0", "0,90,0", "body", "1,1,1", "", "", "true", "", "0,0,60", "", "Runner", "legacy-handle" );
		Row( "events", 30, "Flag: speed", "#ff4459" );
		Row( "shots", 30.2, "0,0,60", "100,0,60", "Body", "12", "", "", "", "" );
		rings.Call( "buffer.push", [Text( "cue" ), Int( 1 ), Number( 2.5 )], 30 );
		var id = host.Book.Save( host.Epoch, rings, "Runner", "e1", Subject.Text, 28, 36, "", "Flag: speed" );
		var old = new SBArchiveBook( host.Store, module.Id, false, host.Epoch );
		var entry = old.Rows.Single( e => e.Id == id );
		Check( entry.Category( ["Flag*:Anticheat"] ) == "Anticheat" && entry.Fields.Count == 0, "Legacy index no longer browsable" );
		var events = SBArchiveSnapshot.Events( entry, old.Payload( entry, host.Epoch ), "a{target}:events", "cue" );
		var view = host.Open( entry, events.Single()["offset"].GetValue<double>() );
		Check( view.Frame( 0, "", 0 ) && view.Draws.Single( d => d.Name == "preview.scrub" ).Number( 1 ) == 30, "Old flag jump failed" );
		var card = view.Draws.Single( d => d.Name == "preview.card" );
		Check( card.Text( 3 ) == "" && card.Text( 4 ) == "Flag: speed" && !card.Text( 6 ).Contains( "ms" ) && !card.Text( 6 ).Contains( "legacy-handle" ), "Legacy player data invented" );
		Check( view.Frame( 0.3, "", 0 ) && view.Draws.Any( d => d.Name == "preview.avatar" ) && view.Draws.Any( d => d.Name == "preview.ring" ) &&
			view.Draws.Any( d => d.Name == "preview.mark" && d.Text( 1 ) == "warning" && d.Text( 2 ) == "Body · 12 dmg · 100 u · 00:02.2" ), "Legacy shot marker or playback lost" );
		view.Close();
		Console.WriteLine( "Legacy index, original pose, private jump, missing metadata and legacy trace playback passed." );
	}
}
