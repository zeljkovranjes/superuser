/// <summary>
/// Remote storage's host-only files and its status: the pending list (order, re-marks, its text), remote.cfg (never
/// quoting the key when it is wrong), remote.txt, the status JSON (never the key) and the restore merge.
/// </summary>
public static class SuperuserRemoteFilesTests
{
	const string Key = "superuser-test-access-key-000000000001";

	public static List<string> Run()
	{
		var failures = new List<string>();
		Pending( failures );
		Config( failures );
		Seed( failures );
		Status( failures );
		Merge( failures );
		Keys( failures );
		return failures;
	}

	static void Keys( List<string> failures )
	{
		var first = SuperuserRemoteKey.Generate();
		var second = SuperuserRemoteKey.Generate();
		if ( first.Length != 64 || SuperuserRemoteAddress.KeyProblem( first ) is not null || first == second ) failures.Add( "generated keys" );
		for ( var i = 0; i < first.Length; i++ )
			if ( SuperuserRemoteText.Digits.IndexOf( first[i] ) < 0 ) failures.Add( "a generated key isn't lowercase hex" );
	}

	static void Pending( List<string> failures )
	{
		var pending = new SuperuserRemotePending();
		pending.Mark( "superuser/records/a.a.json" );
		pending.Mark( "superuser/index_ranks.json" );
		var stamp = pending.StampOf( "superuser/records/a.a.json" );
		pending.Mark( "superuser/records/a.a.json" );
		if ( pending.Count != 2 || pending.At( 1 ) != "superuser/records/a.a.json" ) failures.Add( "a marked path moves to the end" );
		pending.Drop( "superuser/records/a.a.json", stamp );
		if ( pending.Count != 2 ) failures.Add( "a path marked again after its batch was dropped" );
		pending.Drop( "superuser/records/a.a.json", pending.StampOf( "superuser/records/a.a.json" ) );
		if ( pending.Count != 1 ) failures.Add( "a sent path stayed" );
		var back = SuperuserRemotePending.Read( pending.Text() );
		if ( back.Count != 1 || back.At( 0 ) != "superuser/index_ranks.json" || back.IsDirty ) failures.Add( "pending text round trip" );
		if ( SuperuserRemotePending.Read( null ).Count != 0 ) failures.Add( "no file is an empty list" );
		foreach ( var text in new List<string> { "SURP1\n2\nsuperuser/a.json\n", "SURP2\n0\n", "SURP1\n1\nsuperuser/private/remote.cfg\n", "SURP1\n2\nsuperuser/a.json\nsuperuser/a.json\n" } )
		{
			try
			{
				SuperuserRemotePending.Read( text );
				failures.Add( "damaged pending list read: " + text.Replace( "\n", "|" ) );
			}
			catch ( Exception )
			{
			}
		}
	}

	static void Config( List<string> failures )
	{
		var config = new SuperuserRemoteConfig();
		config.Url = "https://store.example.com";
		config.Key = Key;
		config.Id = "00112233445566778899aabbccddeeff";
		config.On = true;
		config.Seq = 41;
		var back = SuperuserRemoteConfig.Read( config.Text() );
		if ( back.Url != config.Url || back.Key != Key || back.Id != config.Id || !back.On || back.Seq != 41 ) failures.Add( "cfg round trip" );
		if ( back.NextU( 10 ) != 42 || back.NextU( 1797500000000L ) != 1797500000000L ) failures.Add( "u is now and always above the last" );
		var broken = new List<string> { config.Text().Replace( "\"on\":true", "\"on\":1" ), config.Text().Replace( Key, "short" ), "{\"key\":\"" + Key + "\"", "" };
		foreach ( var text in broken )
		{
			try
			{
				SuperuserRemoteConfig.Read( text );
				failures.Add( "a broken cfg was read" );
			}
			catch ( Exception e )
			{
				if ( e.Message.Contains( Key ) ) failures.Add( "a cfg error quoted the key" );
			}
		}
	}

	static void Seed( List<string> failures )
	{
		var seed = SuperuserRemoteSeed.Read( " https://Store.Example.com/ \r\n" + Key + "\r\n\r\n  \n" );
		if ( seed.Problem is not null || seed.Url != "https://store.example.com" || seed.Key != Key ) failures.Add( "remote.txt with CRs and blank lines: " + seed.Problem );
		var badKey = SuperuserRemoteSeed.Read( "https://store.example.com\nshort key\n" );
		if ( badKey.Problem is null || !badKey.Problem.Contains( "line 2" ) || badKey.Problem.Contains( "short key" ) ) failures.Add( "a bad key names line 2, not the key" );
		var badUrl = SuperuserRemoteSeed.Read( "http://example.com\n" + Key );
		if ( badUrl.Problem is null || !badUrl.Problem.Contains( "line 1" ) || badUrl.Problem.Contains( Key ) ) failures.Add( "a bad address names line 1" );
		var extra = SuperuserRemoteSeed.Read( "https://store.example.com\n" + Key + "\n\nmore" );
		if ( extra.Problem is null || !extra.Problem.Contains( "line 4" ) || extra.Problem.Contains( Key ) ) failures.Add( "text after the key names its line" );
		if ( SuperuserRemoteSeed.Read( "" ).Problem is null ) failures.Add( "an empty remote.txt was used" );
	}

	static void Status( List<string> failures )
	{
		var off = SuperuserRemoteReply.Parse( SuperuserRemoteStatus.Json( null, 343, 1331491, 2, true, "" ) );
		var expected = "mode,state,url,service,hasKey,local,remote,pending,skipped,done,total,lastOk,error,code,canUse,why";
		if ( off is null || off.Count != 16 || SuperuserRemoteReply.Number( off, "skipped" ) != 2 ) failures.Add( "status fields" );
		else
		{
			foreach ( var name in expected.Split( ',' ) )
				if ( !off.ContainsKey( name ) ) failures.Add( "status lacks " + name );
			if ( SuperuserRemoteReply.Words( off, "state" ) != "off" || SuperuserRemoteReply.Words( off, "mode" ) != "local" ) failures.Add( "status off" );
		}
		var store = new SuperuserMemoryStore();
		var sync = new SuperuserRemoteSync( store, new SuperuserRemoteText() );
		sync.Connect( "https://store.example.com", Key, "00112233445566778899aabbccddeeff", 1000 );
		var json = SuperuserRemoteStatus.Json( sync, 1, 2, 0, false, "Convert first." );
		if ( json.Contains( Key ) || !json.Contains( "\"hasKey\":true" ) || !json.Contains( "\"state\":\"connecting\"" ) || !json.Contains( "\"why\":\"Convert first.\"" ) )
			failures.Add( "status while connecting: " + json );
		var request = sync.TakeOutgoing();
		request.Answer = new SuperuserRemoteFakeService().Answer( request );
		request.LatencyMs = 136;
		sync.Heard( request, new SuperuserRemoteFakeTable(), 2.0, 2000 );
		json = SuperuserRemoteStatus.Json( sync, 0, 0, 0, true, "" );
		if ( json.Contains( Key ) || SuperuserRemoteReply.Number( SuperuserRemoteReply.Parse( json ), "latencyMs" ) != 136 )
			failures.Add( "remote reply latency missing or key exposed" );
		sync.Disconnect();
		if ( SuperuserRemoteStatus.Json( sync, 0, 0, 0, true, "" ).Contains( "latencyMs" ) ) failures.Add( "disconnected service kept its latency" );
	}

	static void Merge( List<string> failures )
	{
		var keys = new List<string> { "superuser/records/ranks.a.json", "superuser/index_players.json.bak", "superuser/backups/2026-12-01/ranks.json", "superuser/players/1/1.json" };
		var values = new List<string> { "old ranks", "old index copy", "backup", "old player" };
		var staged = SuperuserRemoteMerge.Staged( new List<string> { "superuser/records/ranks.a.json", "superuser/config.json" }, new List<string> { "new ranks", "settings" } );
		var stagedKeys = new List<string>();
		var stagedValues = new List<string>();
		SuperuserRemoteMerge.ReadStaged( staged, stagedKeys, stagedValues );
		var removed = SuperuserRemoteMerge.Apply( keys, values, stagedKeys, stagedValues, new SuperuserRemoteText() );
		if ( removed != 2 || keys.Count != 4 || keys.Contains( "superuser/players/1/1.json" ) ) failures.Add( "local mirrored records go" );
		if ( values[keys.IndexOf( "superuser/records/ranks.a.json" )] != "new ranks" || !keys.Contains( "superuser/config.json" ) ) failures.Add( "staged records come in" );
		if ( !keys.Contains( "superuser/index_players.json.bak" ) || !keys.Contains( "superuser/backups/2026-12-01/ranks.json" ) ) failures.Add( "unmirrored records stay" );
		try
		{
			SuperuserRemoteMerge.ReadStaged( SuperuserRemoteMerge.Staged( new List<string> { "superuser/private/remote.cfg" }, new List<string> { "x" } ), stagedKeys, stagedValues );
			failures.Add( "a staged file with a private path was read" );
		}
		catch ( Exception )
		{
		}
	}
}
