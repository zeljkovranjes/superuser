public static class SuperuserReplaySceneTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var main = new CAnticheatClipBuffer();
		var near = new CAnticheatClipBuffer();
		var attacker = new Guid( "00000000-0000-0000-0000-000000000001" );
		var rifle = new CAnticheatGun();
		rifle.Path = "mount://game/models/gear/rifle.mdl";
		rifle.Source = "Workshop 123456789";
		rifle.Mins = new Vector3( -5, -1, -3 );
		rifle.Maxs = new Vector3( 32, 1, 3 );
		rifle.Hold = "rifle";
		rifle.HandRelative = true;
		for ( int i = 0; i <= 20; i++ )
		{
			var now = 20d + i * 0.1;
			main.Frame( now, Vector3.Zero, new Angles( 0, 0, 0 ), Vector3.Zero, i < 10 ? "Mounted rifle" : "", 2 );
			if ( i < 10 ) main.Guns.Sample( now, rifle, Vector3.Forward * i, Rotation.Identity, Vector3.One );
			near.Frame( now, Vector3.Right * (i < 5 ? 768f : 850f), new Angles( 0, 0, 0 ), Vector3.Zero, "", 2 );
		}
		if ( !main.Near( near, 20 ) || main.Near( near, 21 ) ) failures.Add( "Include a witness seen earlier, never stale positions outside the clip" );
		main.Events.Flag( 21.5, "ammo" );
		main.Events.Flag( 20.723, "snap" );
		main.Events.Flag( 19.999, "expired" );
		main.Trace( 20.725, Vector3.Zero, Vector3.Forward * 40, false );
		main.Trace( 20.735, Vector3.Zero, Vector3.Forward * 32, true );
		near.Events.Wound( 20.735, attacker );
		if ( !near.Events.HurtBy( attacker, 20 ) || near.Events.HurtBy( attacker, 21 ) || near.Events.HurtBy( Guid.Empty, 20 ) ) failures.Add( "Only recorded damage by the subject within the window makes a victim" );
		var item = new JsonObject();
		item["name"] = JsonValue.Create( "Test" );
		item["map"] = JsonValue.Create( "test" );
		item["clip"] = JsonNode.Parse( main.Freeze( 22 ) );
		var clip = SuperuserReplayClip.Read( item, "test" );
		if ( clip is null ) { failures.Add( "Failed to decode a recorded rifle" ); return failures; }
		if ( clip.Incidents.Length != 2 || clip.Incidents[0] != 0.723f || clip.Checks[0] != "snap" || clip.Incidents[1] != 1.5f ) failures.Add( "Delayed reports must land at their detection time" );
		clip.Seek( 0.73f );
		if ( clip.Shot != 0 || clip.Hits[0] || !clip.Hits[1] || !clip.Weapon.Visible || !clip.Weapon.HandRelative || clip.Weapon.ModelPath != rifle.Path
			|| clip.Weapon.Source != rifle.Source || clip.Weapon.Maxs.x - clip.Weapon.Mins.x != 37f || MathF.Abs( clip.Weapon.Position.x - 7.3f ) > 0.001f ) failures.Add( "Retain measured fallback and firing pose even without a local model" );
		clip.Seek( 1.1f );
		if ( clip.Weapon.Visible || clip.Shot != 1 ) failures.Add( "Unequipping must hide the gun but preserve earlier hits" );
		clip.Seek( 0.95f );
		if ( !clip.Weapon.Visible || clip.Weapon.Position.x != 9f ) failures.Add( "No interpolation across an equip change" );
		var victim = new JsonObject();
		victim["name"] = JsonValue.Create( "Victim" );
		victim["offset"] = JsonValue.Create( 0.125f );
		victim["victim"] = JsonValue.Create( true );
		victim["clip"] = JsonNode.Parse( near.Freeze( 22 ) );
		var actors = new JsonArray();
		actors.Add( victim );
		var page = new JsonObject();
		page["actors"] = actors;
		if ( !clip.AddActors( page, "test" ) || clip.Others.Count != 1 || !clip.Others[0].Victim || clip.Others[0].Offset != 0.125f || clip.Others[0].Wounds[0] != 0.735f ) failures.Add( "Keep victim timing and role when loading a continuation" );
		victim["offset"] = JsonValue.Create( 11f );
		if ( clip.AddActors( page, "test" ) ) failures.Add( "Refuse an actor from outside the clip" );
		return failures;
	}
}
