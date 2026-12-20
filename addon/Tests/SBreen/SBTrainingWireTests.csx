public static class SBTrainingWireTests
{
	public static List<string> Run()
	{
		var errors = new List<string>();
		var text = new SuperuserRemoteText();
		var wire = new SBTrainingWire( text, new string( 'a', 64 ), "test-map", "test-mode" );
		var other = new SBTrainingWire( text, new string( 'b', 64 ), "test-map", "test-mode" );
		var pin = new string( 'a', 64 );
		var secret = new string( 'e', 64 );
		var grant = new JsonObject();
		grant["stamp"] = JsonValue.Create( 1000L );
		grant["expires"] = JsonValue.Create( 5000L );
		grant["module"] = JsonValue.Create( "trusted" );
		grant["version"] = JsonValue.Create( "1.2.3" );
		grant["build"] = JsonValue.Create( "4.5.6" );
		grant["source"] = JsonValue.Create( pin );
		grant["scope"] = JsonValue.Create( new string( 'b', 64 ) );
		grant["epoch"] = JsonValue.Create( new string( 'c', 32 ) );
		grant["salt"] = JsonValue.Create( new string( 'd', 64 ) );
		// Independent Node HMAC vector for the relay's exact grant-v1 message.
		grant["proof"] = JsonValue.Create( "1a39f0048974b5b1ec572e723a7054841aaa27fc4205ce12df0daa13387fae3c" );
		if ( !SBTrainingWire.Accepts( text, secret, grant, 2000, true, "trusted", "1.2.3", "4.5.6", pin )
			|| SBTrainingWire.Accepts( text, secret, grant, 2000, false, "trusted", "1.2.3", "4.5.6", pin )
			|| SBTrainingWire.Accepts( text, secret, grant, 2000, true, "thirdparty", "1.2.3", "4.5.6", pin )
			|| SBTrainingWire.Accepts( text, secret, grant, 2000, true, "trusted", "1.2.3", "4.5.6", secret )
			|| SBTrainingWire.Accepts( text, secret, grant, 4000, true, "trusted", "1.2.3", "4.5.6", pin ) ) errors.Add( "Registry grant scope or freshness failure." );
		grant["source"] = JsonValue.Create( secret );
		if ( SBTrainingWire.Accepts( text, secret, grant, 2000, true, "trusted", "1.2.3", "4.5.6", secret ) ) errors.Add( "Accepted edited lease." );
		var frame = "500,-1.2";
		for ( int i = 2; i < 42; i++ ) frame += ",0";
		var frames = frame;
		for ( int i = 1; i < 6; i++ ) frames += ";" + frame;
		var player = "12345678901234567";
		var row = wire.Sample( 1000, player, "event-id", "fly", "2.5", frames, "", "", "3" );
		var outcome = wire.Outcome( 2000, "event-id", "staff_dismissed_false_positive" );
		var tag = text.Hex( new SuperuserRemoteHash().Hmac( text.Utf8( new string( 'a', 64 ) ), text.Utf8( "event\nevent-id" ) ) );
		if ( !row.Contains( tag ) || !outcome.Contains( tag ) || other.Outcome( 2000, "event-id", "confirmed_ban" ).Contains( tag ) ) errors.Add( "Outcomes must join only inside this enrollment." );
		if ( row.Contains( player ) || row.Contains( "event-id" ) || row.Contains( "test-map" ) || row.Contains( "test-mode" ) || !row.Contains( "\"label\":\"suspicious\"" ) ) errors.Add( "Leaked identity or unsafe label." );
		foreach ( var token in new string[] { "null", "0,1", "-", "1.", "001", "1e14", "127.0.0.1", player, "2],\"name\":\"x\"" } )
			if ( wire.Sample( 1000, player, "", "baseline", token, frames, "", "", "0" ) is not null ) errors.Add( "Accepted invalid scalar." );
		var profile = "";
		for ( int i = 0; i < 101; i++ ) profile += (i > 0 ? "," : "") + (i == 30 ? "500000000000" : "0");
		var weapon = pin + ",,";
		for ( int i = 0; i < 21; i++ ) weapon += ",1";
		if ( wire.Sample( 1000, player, "", "baseline", "0", frames, weapon, profile, "0" ) is null ) errors.Add( "Discarded a legitimate squared moment." );
		if ( wire.Sample( 1000, player, "", "baseline", "0", frames.Replace( "-1.2", player ), "", "", "0" ) is not null
			|| wire.Sample( 1000, player, "", "baseline", "0", frames, "chat,,,1", "", "0" ) is not null
			|| wire.Sample( 1000, player, "", "baseline", "0", frames, "", "NaN", "0" ) is not null
			|| wire.Sample( 1000, player, "event-id", "baseline", "0", frames, "", "", "0" ) is not null
			|| wire.Outcome( 2000, "event-id", "suspicious" ) is not null ) errors.Add( "Unsafe payload accepted." );
		return errors;
	}
}
