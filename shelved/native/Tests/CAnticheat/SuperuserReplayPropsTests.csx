/// <summary>Real encoder to replay cursor: the incident is not the start of the recording, and a release isn't the end of motion.</summary>
public static class SuperuserReplayPropsTests
{
	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "Replay props: " + what );
	}

	static void Sample( CAnticheatPropBuffer ring, double time, int id, string path, string source, BBox bounds, float x, float yaw, Vector3 contact, int state )
	{
		if ( id != ring.ModelId ) ring.Describe( id, path, source, bounds );
		ring.Sample( time, new Vector3( x, 0, 20 ), new Angles( 0, yaw, 0 ).ToRotation(), new Vector3( 2, 1, 1 ), contact, state );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var empty = SuperuserReplayProps.Read( new JsonObject() );
		Check( failures, "old clips have no prop", empty is not null && !empty.Visible && !empty.Holding );
		var ring = new CAnticheatPropBuffer();
		var bounds = new BBox( new Vector3( -4, -5, 0 ), new Vector3( 4, 5, 8 ) );
		var contact = new Vector3( 4, 0, 2 );
		var model = "models/crate.vmdl";
		var source = "Workshop 123";
		var mount = "mount://hl2/models/props/barrel.vmdl";
		Sample( ring, 30.1, 17, model, source, bounds, 0, 0, contact, 1 );
		Sample( ring, 30.2, 17, model, source, bounds, 8, 90, contact, 1 );
		Sample( ring, 30.3, 17, model, source, bounds, 24, 90, Vector3.Zero, 0 );
		Sample( ring, 30.4, 17, model, source, bounds, 52, 90, Vector3.Zero, 0 );
		Sample( ring, 30.5, 42, mount, mount, bounds, 200, 0, contact, 2 );
		Sample( ring, 30.6, 42, mount, mount, bounds, 205, 0, Vector3.Zero, 3 );
		ring.Remove( 30.7 );
		var data = new JsonObject();
		ring.Write( data, 30, 30.7 );
		var props = SuperuserReplayProps.Read( SuperuserJson.Parse( data.ToJsonString() ) );
		if ( props is null )
		{
			failures.Add( "Replay props: refused the host's encoded track" );
			return failures;
		}
		Check( failures, "no target before the first actual grab", !props.Visible && !props.Holding );
		props.Seek( 0.15f );
		Check( failures, "before the incident, interpolate the pose and rotate the scaled local contact with it",
			props.Holding && props.Visible && props.Source == source && props.ModelPath == model && MathF.Abs( props.Position.x - 4f ) < 0.01f
			&& props.Position.z == 24f && MathF.Abs( props.Point.x - 9.657f ) < 0.01f && MathF.Abs( props.Point.y - 5.657f ) < 0.01f );
		props.Seek( 0.35f );
		Check( failures, "drop ends the beam but the tossed prop keeps moving", !props.Holding && props.Visible && MathF.Abs( props.Position.x - 38f ) < 0.01f );
		props.Seek( 0.49f );
		Check( failures, "no interpolation between different bodies", props.Position.x == 52f && props.ModelPath == model );
		props.Seek( 0.5f );
		Check( failures, "gravity pulls use the next target without drawing a beam", !props.Holding && props.Visible && props.Source == mount && props.Position.x == 200f );
		props.Seek( 0.65f );
		Check( failures, "freeze holds the measured location", props.Frozen && !props.Holding && props.Position.x == 205f );
		props.Seek( 0.7f );
		Check( failures, "removal hides the prop", !props.Visible && !props.Frozen && !props.Holding && props.Source == "" );
		props.Seek( 0.2f );
		Check( failures, "rewind restores model and contact", props.Holding && props.ModelPath == model && MathF.Abs( props.Point.y - 8f ) < 0.01f );
		props.Seek( 0f );
		Check( failures, "rewind before pickup hides the future object", !props.Visible && !props.Holding );

		var rows = data["props"] as JsonArray;
		rows[1][0] = JsonValue.Create( 100 );
		Check( failures, "reject repeated clocks", SuperuserReplayProps.Read( data ) is null );
		rows[1][0] = JsonValue.Create( 200 );
		rows[0][9] = JsonValue.Create( 0 );
		Check( failures, "reject a zero quaternion", SuperuserReplayProps.Read( data ) is null );

		var extreme = new BBox( new Vector3( -65536, -65536, -65536 ), new Vector3( -65535, -65535, -65535 ) );
		var huge = new Transform( new Vector3( -100000000, -100000000, -100000000 ), new Rotation( -0.5f, -0.5f, -0.5f, -0.5f ), new Vector3( -256, -256, -256 ) );
		var label = new string( '武', 128 );
		for ( int i = 0; i < 160; i++ )
		{
			ring.Describe( i + 1, model, label, extreme );
			ring.Sample( 40 + i / 16.0, huge.Position, huge.Rotation, huge.Scale, extreme.Mins, 1 );
		}
		var full = new JsonObject();
		ring.Write( full, 40, 50 );
		var json = full.ToJsonString();
		var wrapped = SuperuserReplayProps.Read( SuperuserJson.Parse( json ) );
		if ( wrapped is not null ) wrapped.Seek( 10f );
		Check( failures, "full ring fits the page even on every-frame switches; retain the newest geometry and identifiers",
			json.Length <= 25600 && wrapped is not null && wrapped.Times[0] == 2f && wrapped.Source == label && wrapped.ModelPath == model && wrapped.Bounds.Mins.x == -65536f );
		return failures;
	}
}
