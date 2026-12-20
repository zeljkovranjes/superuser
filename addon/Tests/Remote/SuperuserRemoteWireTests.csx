/// <summary>
/// Remote storage's wire format against the vectors the service side passes too: HMAC (RFC 4231 case 2 and the
/// protocol's), the batch JSON and its base64url, the framed answer; and the checks at its edges: addresses, keys,
/// answers whose length doesn't fit, refusals.
/// </summary>
public static class SuperuserRemoteWireTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Signing( failures );
		Batch( failures );
		Frames( failures );
		Addresses( failures );
		Replies( failures );
		return failures;
	}

	static void Signing( List<string> failures )
	{
		var text = new SuperuserRemoteText();
		var hash = new SuperuserRemoteHash();
		var rfc = text.Hex( hash.Hmac( text.Utf8( "Jefe" ), text.Utf8( "what do ya want for nothing?" ) ) );
		if ( rfc != "5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843" ) failures.Add( "RFC 4231 case 2: " + rfc );
		var key = text.Utf8( "superuser-test-access-key-0001" );
		var signed = text.Hex( hash.Hmac( key, text.Utf8( "session/init?w=00112233445566778899aabbccddeeff&n=0123456789abcdef0123456789abcdef&t=1797500000000" ) ) );
		if ( signed != "2a31d501dddfc74c973f33bb21c81b56be8a1ebc0d89fe3bf10793e5242ac455" ) failures.Add( "protocol vector: " + signed );
		var query = hash.Signed( text, key, "session/init", "w=00112233445566778899aabbccddeeff", "0123456789abcdef0123456789abcdef", 1797500000000L );
		if ( query != "w=00112233445566778899aabbccddeeff&n=0123456789abcdef0123456789abcdef&t=1797500000000&sig=2a31d501dddfc74c973f33bb21c81b56be8a1ebc0d89fe3bf10793e5242ac455" )
			failures.Add( "signed query: " + query );
		// A key over 64 bytes is hashed first; a message over many blocks
		var thousand = new string( 'a', 1000 );
		if ( text.Hex( hash.Sha256( text.Utf8( thousand ) ) ) != "41edece42d63e8d9bf515a9ba6932e1c20cbc9f5a5d134645adb5db1b9737ea3" ) failures.Add( "sha-256 of 1000 bytes" );
	}

	static void Batch( List<string> failures )
	{
		var text = new SuperuserRemoteText();
		var json = SuperuserRemoteBatch.Write( new List<string> { "superuser/records/ranks.a.json" },
			new List<string> { "{\"v\":1,\"name\":\"Zo\u00EB \u2713\"}" }, new List<string> { "superuser/players/old.row" }, false, text );
		var expected = "eyJwdXQiOltbInN1cGVydXNlci9yZWNvcmRzL3JhbmtzLmEuanNvbiIsIntcInZcIjoxLFwibmFtZVwiOlwiWm_DqyDinJNcIn0iXV0sImRlbCI6WyJzdXBlcnVzZXIvcGxheWVycy9vbGQucm93Il19";
		if ( text.Base64Url( text.Utf8( json ) ) != expected ) failures.Add( "batch vector: " + json );
		var back = text.FromBase64Url( expected );
		if ( text.FromUtf8( back, 0, back.Length ) != json ) failures.Add( "base64url back" );
		if ( text.Quote( "a\u0001\"\\\n" ) != "\"a\\u0001\\\"\\\\\\n\"" ) failures.Add( "control characters escaped" );
		var pieces = text.Pieces( new string( 'x', 12001 ), SuperuserRemoteBatch.PieceSize );
		if ( pieces.Count != 3 || pieces[2].Length != 1 ) failures.Add( "pieces of 6,000" );

		// Taken from the front of the pending list, the size limit closes a batch, a missing body is a delete
		var table = new SuperuserRemoteFakeTable();
		var pending = new SuperuserRemotePending();
		table.Marking = pending;
		table.Put( "superuser/records/a.a.json", new string( 'a', 150000 ) );
		table.Put( "superuser/records/b.a.json", new string( 'b', 100000 ) );
		pending.Mark( "superuser/players/gone.row" );
		var batch = SuperuserRemoteBatch.Build( pending, table, text, SuperuserRemoteBatch.MostRecords, true );
		if ( batch.Paths.Count != 1 || batch.Complete ) failures.Add( "the size limit closes a batch" );
		pending.Drop( batch.Paths[0], batch.Stamps[0] );
		batch = SuperuserRemoteBatch.Build( pending, table, text, SuperuserRemoteBatch.MostRecords, true );
		if ( batch.Paths.Count != 2 || !batch.Complete || !batch.Json.Contains( "\"del\":[\"superuser/players/gone.row\"]" ) || !batch.Json.EndsWith( ",\"complete\":true}" ) )
			failures.Add( "the last upload batch is complete, a missing body a delete" );
		// 500,001 two-byte characters: 1,000,002 bytes
		table.Put( "superuser/records/huge.a.json", new string( '\u00E9', 500001 ) );
		batch = SuperuserRemoteBatch.Build( pending, table, text, SuperuserRemoteBatch.MostRecords, false );
		if ( batch.Skipped.Count != 1 || batch.Json.Contains( "huge" ) ) failures.Add( "a body over 1,000,000 bytes is left out" );
		var nul = new SuperuserRemotePending();
		table.Marking = nul;
		table.Put( "superuser/records/nul.a.json", "{\"a\":\"x\u0000y\"}" );
		table.Put( "superuser/records/fine.a.json", "{}" );
		batch = SuperuserRemoteBatch.Build( nul, table, text, SuperuserRemoteBatch.MostRecords, false );
		if ( batch.Skipped.Count != 1 || batch.Skipped[0] != "superuser/records/nul.a.json" || batch.Json.Contains( "nul.a" ) || !batch.Json.Contains( "fine.a" ) )
			failures.Add( "a body holding U+0000 is left out" );
		var counted = table.Mirrored();
		if ( counted[0] != 3 ) failures.Add( "records the protocol can't carry aren't counted: " + counted[0] );
	}

	static void Frames( List<string> failures )
	{
		var text = new SuperuserRemoteText();
		var data = SuperuserRemoteFrame.Frame( "{\"ok\":true,\"v\":1}", text );
		if ( data.Length != 768 || data[3] != 17 || data[4] != 123 || data[5] != 34 || data[6] != 111 || data[7] != 107 || data[21] != 0 )
			failures.Add( "framed answer bytes" );
		if ( SuperuserRemoteFrame.Unframe( data, text ) != "{\"ok\":true,\"v\":1}" ) failures.Add( "unframe" );
		data[0] = 1;
		if ( SuperuserRemoteFrame.Unframe( data, text ) is not null ) failures.Add( "a length past the data was read" );
		if ( SuperuserRemoteFrame.Length( 0, 32, 0, 1, 1000000 ) >= 0 ) failures.Add( "an answer over 2 MiB was accepted" );
		if ( SuperuserRemoteFrame.Length( 0, 0, 3, 0, 256 ) >= 0 ) failures.Add( "a length longer than one row of pixels was accepted" );
		if ( SuperuserRemoteFrame.Fits( 255, 1 ) || SuperuserRemoteFrame.Fits( 256, SuperuserRemoteFrame.MaximumRows + 1 ) || !SuperuserRemoteFrame.Fits( 256, 1 ) )
			failures.Add( "picture sizes" );
		if ( SuperuserRemoteFrame.MaximumRows != 2731 ) failures.Add( "rows for 2 MiB" );
	}

	static void Addresses( List<string> failures )
	{
		var good = new List<string> { "https://storage.example.workers.dev/", "HTTPS://Store.Example.com:8443/api/v1", "http://localhost:8080", "https://localhost" };
		var tidy = new List<string> { "https://storage.example.workers.dev", "https://store.example.com:8443/api/v1", "http://localhost:8080", "https://localhost" };
		for ( var i = 0; i < good.Count; i++ )
			if ( SuperuserRemoteAddress.Tidy( good[i] ) != tidy[i] ) failures.Add( "address refused: " + good[i] );
		var bad = new List<string> { "http://example.com", "https://1.2.3.4", "https://[::1]", "https://user@example.com", "https://example.com/?a=1",
			"https://example.com/#x", "ftp://example.com", "https://example", "https://example.com:99999", "https://exa mple.com", "https://" + new string( 'a', 200 ) + ".com", "" };
		foreach ( var url in bad )
			if ( SuperuserRemoteAddress.Tidy( url ) != "" || SuperuserRemoteAddress.Problem( url ) is null ) failures.Add( "address accepted: " + url );
		if ( SuperuserRemoteAddress.KeyProblem( "superuser-dev-access-key-000000000001" ) is not null || SuperuserRemoteAddress.KeyProblem( "AbC.def_~+/=0123456789-abcdefghijkl" ) is not null )
			failures.Add( "a good key was refused" );
		foreach ( var key in new List<string> { "superuser-dev-access-key-0000000001\"x", "superuser-dev-access-key-0000000001!x", "superuser-dev-access-key-0000000001'x" } )
			if ( SuperuserRemoteAddress.KeyProblem( key ) != "The access key must be 32 to 128 letters, digits and - . _ ~ + / =" ) failures.Add( "a key with a quote or ! was accepted" );
		foreach ( var key in new List<string> { "superuser-dev-access-key-0001", "has a space in the key 123 and then some more", new string( 'k', 129 ), "caf\u00E9-access-key-000000000000000001" } )
		{
			var problem = SuperuserRemoteAddress.KeyProblem( key );
			if ( problem is null || problem.Contains( key ) ) failures.Add( "key accepted or repeated: " + key.Length );
		}
		if ( SuperuserRemoteAddress.AuditArguments( "connect https://store.example.com/path superuser-dev-access-key-0001" ) != "connect https://store.example.com" )
			failures.Add( "connect's audit arguments" );
		if ( SuperuserRemoteAddress.AuditArguments( "upload superuser-dev-access-key-0001" ) != "upload" ) failures.Add( "upload's audit arguments" );
		if ( SuperuserRemoteAddress.AuditArguments( "superuser-dev-access-key-0001 x" ) != "" ) failures.Add( "an unknown action kept in the audit" );
		if ( !SuperuserRemotePaths.IsMirrored( "superuser/records/ranks.a.json" ) || !SuperuserRemotePaths.IsMirrored( "superuser/index_players.json" ) )
			failures.Add( "records are mirrored" );
		foreach ( var path in new List<string> { "superuser/backups/2026-12-05/ranks.json", "superuser/exports/a.json", "superuser/private/remote.cfg",
			"superuser/damaged/1-x.a.json", "superuser/index_players.json.bak", "superuser/records/x.corrupt", "other/x.json", "superuser/a/../b.json" } )
			if ( SuperuserRemotePaths.IsMirrored( path ) ) failures.Add( "mirrored: " + path );
		if ( SuperuserRemotePaths.IsSafe( "superuser/records/caf\u00E9.json" ) ) failures.Add( "a non-ASCII path from the service is safe" );
		foreach ( var path in new List<string> { "superuser/private/sbreen/installed.a.json", "superuser/private/sbreen/installed.b.json",
			"superuser/private/sbreen/hello-" + new string( 'a', 64 ) + ".json", "superuser/private/config.json.bak", "superuser/private/nested/data.row" } )
			if ( SuperuserRemotePaths.IsRecord( path ) || SuperuserRemotePaths.IsMirrored( path ) || SuperuserRemotePaths.IsSafe( path ) )
				failures.Add( "private host file selected for import or sync: " + path );
		if ( !SuperuserRemotePaths.IsSafe( "superuser/records/modules/propprotection.buddies.json" ) ) failures.Add( "module data must still sync" );
		// Only paths the record table holds (the data store's own rule)
		foreach ( var path in new List<string> { "superuser/logs/2099-01-01.ndjson", "superuser/screenshots/x.json", "superuser/audit/2026-12-01.json", "superuser/storage.json", "superuser/records/x.txt" } )
			if ( SuperuserRemotePaths.IsSafe( path ) || SuperuserRemotePaths.IsRecord( path ) ) failures.Add( "a path the record table never holds is safe: " + path );
		if ( !SuperuserRemotePaths.IsSafe( "superuser/players/12/123.row" ) || !SuperuserRemotePaths.IsRecord( "superuser/index_players.json.bak" ) ) failures.Add( "record paths" );
		foreach ( var url in new List<string> { "https://0x7f.0x1", "https://10.0xa0001", "https://example.1com", "https://1.2.3.4" } )
			if ( SuperuserRemoteAddress.Tidy( url ) != "" ) failures.Add( "an address whose last label starts with a digit was accepted: " + url );
	}

	static void Replies( List<string> failures )
	{
		var init = SuperuserRemoteReply.Read( "{\"ok\":true,\"v\":1,\"service\":\"Cloudflare D1\\u0007\",\"records\":3,\"bytes\":40,\"writer\":\"\",\"seq\":5,\"complete\":true,\"now\":1}", "init" );
		if ( !init.Ok || init.Service != "Cloudflare D1" || init.Records != 3 || init.Seq != 5 ) failures.Add( "init answer" );
		var seq = SuperuserRemoteReply.Read( "{\"ok\":false,\"code\":\"seq\",\"error\":\"Old change.\",\"seq\":99}", "push" );
		if ( !seq.Readable || seq.Ok || seq.Code != "seq" || seq.Seq != 99 || seq.Error != "Old change." ) failures.Add( "seq refusal" );
		if ( SuperuserRemoteReply.Read( "", "init" ).Code != "offline" || SuperuserRemoteReply.Read( "<html>", "init" ).Code != "answer" ) failures.Add( "no answer, bad answer" );
		if ( SuperuserRemoteReply.Read( "{\"ok\":true,\"records\":-1}", "init" ).Readable ) failures.Add( "a negative count was read" );
		var pull = SuperuserRemoteReply.Read( "{\"ok\":true,\"complete\":true,\"seq\":7,\"records\":[[\"superuser/a.json\",\"{}\"]],\"next\":\"\"}", "pull" );
		if ( !pull.Ok || pull.Paths.Count != 1 || pull.Bodies[0] != "{}" || pull.Seq != 7 ) failures.Add( "pull page" );
		if ( SuperuserRemoteReply.Read( "{\"ok\":true,\"complete\":true,\"records\":[],\"next\":\"\"}", "pull" ).Readable ) failures.Add( "a pull page without seq was read" );
		if ( SuperuserRemoteReply.Read( "{\"ok\":true,\"complete\":true,\"records\":[[\"a\"]],\"next\":\"\"}", "pull" ).Readable ) failures.Add( "a broken record pair was read" );
	}
}
