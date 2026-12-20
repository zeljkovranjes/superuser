/// <summary>Playback seeks use recorded seconds, not sample indices. A broken sample invalidates the whole replay.</summary>
public static class SuperuserReplayClipTests
{
	const string First = "[0,10,20,30,0,179,359,0,0,0,\"pistol\",2]";
	const string Turn = "[0.1,30,24,30,10,-179,1,120,0,0,\"rifle\",10]";
	const string Snap = "[0.2,40,24,30,10,-80,1,90,0,0,\"rifle\",3]";
	const string Last = "[1,120,104,30,0,-80,1,0,0,0,\"\",4]";
	const string Shot = "[0.15,30,24,94,500,100,50,false]";
	const string Hit = "[0.15,32,24,94,480,110,65,true]";

	static SuperuserReplayClip Read( string frames, string shots, string current )
	{
		var json = "{\"name\":\"Target\",\"map\":\"test\",\"clip\":{\"frames\":[" + frames + "],\"traces\":[" + shots + "]}}";
		return SuperuserReplayClip.Read( SuperuserJson.Parse( json ), current );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var frames = First + "," + Turn + "," + Snap + "," + Last;
		var shots = Shot + "," + Hit;
		var clip = Read( frames, shots, "test" );
		if ( clip is null )
		{
			failures.Add( "Replay: a valid movement clip with two simultaneous pellets was refused" );
			return failures;
		}
		clip.Seek( 0.05f );
		Check( failures, "interpolate through 180 and 360 without inventing a snap or changing weapons early",
			clip.Position.x == 20f && clip.Position.y == 22f && clip.View.pitch == 5f && clip.View.yaw == 180f
			&& clip.View.roll == 360f && clip.Weapons[clip.Frame] == "pistol" && !clip.Snaps[1] && clip.Snaps[2] );
		clip.Seek( 0.15f );
		Check( failures, "include every pellet exactly at its time and use recorded endpoints and hit flags",
			clip.Shot == 1 && !clip.Hits[0] && clip.Hits[1] && clip.Starts[1].x == 32f && clip.Ends[1].z == 65f );
		clip.Seek( 0.6f );
		Check( failures, "uneven sample intervals use elapsed time while holding stance until the next frame",
			MathF.Abs( clip.Position.x - 80f ) < 0.001f && MathF.Abs( clip.Position.y - 64f ) < 0.001f && clip.Flags[clip.Frame] == 3 );
		clip.Seek( 12f );
		Check( failures, "stop on the final pose and weapon", clip.Position.x == 120f && clip.Flags[clip.Frame] == 4 && clip.Weapons[clip.Frame] == "" );
		clip.Seek( -1f );
		Check( failures, "rewind clears future traces and resets the pose", clip.Time == 0f && clip.Position.x == 10f && clip.Shot == -1 );

		var respawn = Read( First + "," + Last + ",[2,800,104,30,0,0,0,0,0,0,\"\",2]", "", "test" );
		if ( respawn is not null ) respawn.Seek( 1.5f );
		Check( failures, "do not interpolate a death into a flight to spawn", respawn is not null && respawn.Position.x == 120f );
		var single = Read( First, "", "test" );
		Check( failures, "a single snapshot opens without a divide by zero", single is not null && single.Duration == 0f && single.Position.x == 10f );
		var edges = Read( Turn, "[0,0,0,0,12,0,0,false],[10,1,2,3,4,5,6,true]", "test" );
		Check( failures, "a shot before the first movement uses its own start", edges is not null && edges.Shot == 0 && edges.Starts[0].x == 0f );
		if ( edges is not null )
		{
			edges.Seek( 10f );
			Check( failures, "a shot after the final frame still plays", edges.Duration == 10f && edges.Shot == 1 && edges.Position.x == 30f );
		}
		Check( failures, "wrong and missing map keys cannot play", Read( frames, shots, "elsewhere" ) is null && Read( frames, shots, "" ) is null );
		Check( failures, "require movement and a valid clock origin", Read( "", shots, "test" ) is null && Read( Last, "", "test" ) is null );
		Check( failures, "refuse duplicate or reversed movement and reversed shot clocks",
			Read( First + "," + First, "", "test" ) is null && Read( First + "," + Last + "," + Turn, "", "test" ) is null
			&& Read( First, Shot + ",[0.1,0,0,0,0,0,0,true]", "test" ) is null );
		Check( failures, "a corrupt field never becomes zero or an invented miss",
			Read( First + ",[1,1,2,3]", "", "test" ) is null && Read( First, "[1,1,2,3,4,5,6,1]", "test" ) is null
			&& Read( "[0,1e99,0,0,0,0,0,0,0,0,\"\",0]", "", "test" ) is null
			&& Read( "[0,0,0,0,0,0,0,0,0,0,\"\",16]", "", "test" ) is null );
		Check( failures, "refuse traces beyond the recording window", Read( First, "[10.1,0,0,0,0,0,0,false]", "test" ) is null );
		var pellets = new List<string>();
		for ( int i = 0; i < 128; i++ ) pellets.Add( Shot );
		var burst = string.Join( ",", pellets );
		Check( failures, "accept a full burst but reject overflow", Read( First, burst, "test" ) is not null && Read( First, burst + "," + Hit, "test" ) is null );
		return failures;
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "Replay: " + what );
	}
}
