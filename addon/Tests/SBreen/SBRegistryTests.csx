/// <summary>Registry boundaries: exact UTF-8 pins, immutable source maps, transport framing and update review.</summary>
public static class SBRegistryTests
{
	static void Abilities( List<string> failures )
	{
		var names = new List<string> { "console.print", "storage.kv", "permissions.read", "settings.read", "settings.register",
			"commands.register", "commands.bulk", "bans.create", "players.read", "chat.read", "ui.webview", "ui.web_view",
			"http.read", "domain:configured", "domain:images.example.org", "game:sandbox", "addon:org.addon", "requires:pack@1",
			"optional:pack@1", "slot:account", "ui.tab:home", "ui.contextAction:player", "events.hook:arena@1.0.0+/score",
			"module:arena@1.0.0+", "module:arena@1.0.0", "exports:score", "game.property:Runner.Score", "table:cars",
			"gui:hud", "gui:world", "gui:panel", "gui:nameplate", "bind:k", "menu:bar", "menu:context", "menu:tab",
			"tag:prop", "tag:world", "tag:remove", "tag:player", "picker.getItems", "picker.filterItem", "picker.validateManualId", "picker.formatManualItem" };
		foreach ( var area in "chat scoreboard nameplates vitals ammo inventory killfeed notices toolinfo pickups ownerlabel hints panel:Health".Split( ' ' ) )
			names.Add( "replaces:" + area );
		foreach ( var audience in new List<string> { "host", "staff", "owner", "everyone", "perm:arena.view" } )
			names.Add( "data:player.score:" + audience );
		foreach ( var spec in SBCatalog.All() )
			if ( spec.Context != "pure" ) names.Add( spec.Context == "event" ? "events." + spec.Name : spec.Name );
		foreach ( var name in names )
		{
			var review = new SBRegistryAbility( name );
			if ( review.Unknown || string.IsNullOrWhiteSpace( review.Explanation ) || string.IsNullOrEmpty( review.Switch ) )
				failures.Add( "No owner explanation for " + name );
		}
		var unknown = new SBRegistryAbility( "future.special" );
		if ( !unknown.Risky || !unknown.Unknown || unknown.Explanation != "Unknown ability: future.special" ) failures.Add( "Unknown ability was hidden or trusted." );
		if ( !new SBRegistryAbility( "module:arena@1.0.0+" ).Explanation.Contains( "newer 1.x" ) || !new SBRegistryAbility( "module:arena@1.0.0" ).Explanation.Contains( "exactly" ) )
			failures.Add( "Module ranges and exact requirements were not distinguished." );
		var web = new SBRegistryAbility( "domain:images.example.org", true );
		if ( !web.Risky || !web.Explanation.Contains( "images.example.org" ) || web.Switch != "moderation.module_images" )
			failures.Add( "Web image exposure was not explained." );
		foreach ( var name in new List<string> { "replaces:chat", "replaces:scoreboard", "replaces:ammo", "data:server.score:everyone", "bans.create", "gui.run" } )
			if ( !new SBRegistryAbility( name ).Risky ) failures.Add( "Risky ability was not highlighted: " + name );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		Abilities( failures );
		if ( SBRegistryWire.Identified( "" ) || SBRegistryWire.Identified( "123456" ) || SBRegistryWire.Identified( "7656119800000000x" )
			|| !SBRegistryWire.Identified( "76561198000000001" ) ) failures.Add( "Registry viewer verification accepted an offline identity or rejected an authenticated Steam ID." );
		var offline = SuperuserJson.Parse( SBRegistryWire.Unavailable( 60, false ) );
		if ( offline["ok"].GetValue<bool>() || offline["retryAfter"].GetValue<int>() != 60 || offline.ContainsKey( "banned" ) )
			failures.Add( "An outage was presented as an account ban or a successful registry action." );
		var text = new SuperuserRemoteText();
		var hash = SBRegistryWire.Hash( text, "α\r\n" );
		if ( hash != "e44d74fd467a8e25324a9a861839e9283d40c4895aaa52ae761aaadefe7b8403" ) failures.Add( "Pin did not cover exact UTF-8 including CRLF." );
		if ( !SBRegistryWire.Newer( "1.10.0", "1.9.9" ) || SBRegistryWire.Newer( "1.2.0", "1.10.0" ) || SBRegistryWire.Newer( "1.2.0", "1.2.0" ) || SBRegistryWire.Newer( "1.2.0", "broken" ) )
			failures.Add( "Version order permitted an unintended downgrade or suppressed an update." );
		var list = new SBRegistryWire( "registry.list", SuperuserJson.Parse( "{\"search\":\"&n=bad#\",\"category\":\"ui\",\"verified\":true,\"page\":0}" ), text, hash );
		if ( !list.Next().Query.EndsWith( "&a=" + hash.Substring( 0, 16 ) ) ) failures.Add( "Missing private registry account selector." );
		if ( list.Next().Query.Contains( "&n=" ) || list.Query.Contains( "#" ) ) failures.Add( "Search text escaped into request fields." );
		var history = new SBRegistryWire( "registry.history", SuperuserJson.Parse( "{\"id\":\"review\",\"page\":2}" ), text, hash );
		if ( history.Next().Op != "list" || !history.Next().Query.StartsWith( "history=review&page=2&a=" ) ) failures.Add( "Release selector lost its page, module or auth binding." );
		var get = new JsonObject();
		get["id"] = JsonValue.Create( "review" );
		get["hash"] = JsonValue.Create( hash );
		var request = new SBRegistryWire( "registry.get", get, text, hash );
		get["version"] = JsonValue.Create( "1.0.0" );
		get["hash"] = JsonValue.Create( SBRegistryWire.Hash( text, "α\n" ) );
		var rejected = false;
		try { request.CheckPin( get ); } catch ( Exception ) { rejected = true; }
		if ( !rejected ) failures.Add( "Registry accepted a substituted revision." );
		PublicReads( failures, text, hash );
		Manifest( failures, text, hash );
		Publication( failures, text, hash );
		Moderation( failures, text, hash );
		Removals( failures, text, hash );
 		Reviews( failures, text, hash );
		var diff = SBRegistryDiff.Compare( "same\nfirst\nkeep\nlast\n", "same\nnew\nkeep\nend\n" );
		if ( !diff.Contains( "- first\n+ new" ) || !diff.Contains( "  keep\n- last\n+ end" ) || diff.Contains( "same" ) ) failures.Add( "Review omitted a changed line or an unchanged anchor." );
		if ( SBRegistryDiff.Compare( "line", "line\n" ) == "" ) failures.Add( "Review hid the added final newline." );
		// Two overlapping copy tokens (distances 1 and 18), read LSB-first by the Worker.
		var packed = SBRegistryPack.Smaller( text.Utf8( new string( 'a', 37 ) ) );
		if ( packed is null || text.Hex( packed ) != "0661000f011f" ) failures.Add( "Unexpected lz1 overlapping-copy stream." );
		return failures;
	}

	static void PublicReads( List<string> failures, SuperuserRemoteText text, string hash )
	{
		var input = SuperuserJson.Parse( "{\"id\":\"demo\",\"search\":\"a&viewer=other\",\"category\":\"\",\"verified\":false,\"page\":0,\"filter\":\"all\",\"sort\":\"newest\"}" );
		input["hash"] = JsonValue.Create( hash );
		foreach ( var op in new List<string> { "list", "get", "history", "reviews" } )
		{
			var request = new SBRegistryWire( "registry." + op, input, text, "", "76561198000000001" ).Next();
			if ( !request.Query.Contains( "&public=1" ) || request.Query.Contains( "viewer=" ) || request.Query.Contains( "&a=" )
				|| op == "get" && !request.Query.Contains( "hash=" + hash ) )
				failures.Add( "Public request lost its pin or disclosed a host or viewer identity: " + op );
		}
		input["favorites"] = JsonValue.Create( true );
		foreach ( var op in new List<string> { "list", "visit", "stats", "subscribe", "mod", "publish", "rate", "helpful", "review" } )
		{
			var refused = false;
			try { new SBRegistryWire( "registry." + op, input, text, "", "76561198000000001" ); }
			catch ( Exception ) { refused = true; }
			if ( !refused ) failures.Add( "Allowed a private request on the public catalog: " + op );
		}
	}

	static void Removals( List<string> failures, SuperuserRemoteText text, string hash )
	{
		if ( !SBRegistryWire.CanModerate( "withdraw", "", true, false ) || !SBRegistryWire.CanModerate( "dependents", "", true, false )
			|| SBRegistryWire.CanModerate( "withdraw", "admin", false, true ) || SBRegistryWire.CanModerate( "dependents", "", false, false ) )
			failures.Add( "Authors must be able to preview and withdraw only their own releases." );
		foreach ( var action in new List<string> { "unlist", "delete", "security", "purge" } )
		{
			if ( SBRegistryWire.CanModerate( action, "", true, false ) || !SBRegistryWire.CanModerate( action, "admin", false, false )
				|| SBRegistryWire.CanModerate( action, "moderator", false, false ) != (action != "purge" && action != "security") )
				failures.Add( "Incorrect registry role for " + action );
		}

		var viewer = "76561198000000001";
		foreach ( var action in new List<string> { "dependents", "withdraw", "security", "purge", "unlist", "delete" } )
		{
			var input = SuperuserJson.Parse( "{\"target\":\"arena\",\"reason\":\"Unsafe permission check\"}" );
			input["action"] = JsonValue.Create( action );
			var exact = action == "dependents" || action == "withdraw" || action == "security";
			var security = action == "security" || action == "purge";
			if ( exact ) input["hash"] = JsonValue.Create( hash );
			if ( security ) input["security"] = JsonValue.Create( true );
			var wire = new SBRegistryWire( "registry.mod", input, text, hash, viewer );
			var payload = text.FromBase64Url( wire.Query.Substring( 2 ) );
			var sent = SuperuserJson.Parse( text.FromUtf8( payload, 0, payload.Length ) );
			if ( sent["target"].GetValue<string>() != "arena" || sent["viewer"].GetValue<string>() != viewer
				|| exact && sent["hash"].GetValue<string>() != hash || security != sent.ContainsKey( "security" )
				|| security && (!sent["security"].GetValue<bool>() || sent["reason"].GetValue<string>() != "Unsafe permission check") )
				failures.Add( "Removal changed the chosen release, security intent, reason or principal: " + action );
			var receipt = SuperuserJson.Parse( "{\"dependents\":[\"duels\",\"skirmish\"],\"dependentsTotal\":2,\"dependentsTruncated\":false,\"dependentsIncomplete\":true}" );
			if ( security ) receipt["security"] = JsonValue.Create( true );
			wire.CheckModeration( receipt );
			receipt["security"] = JsonValue.Create( !security );
			var accepted = true;
			try { wire.CheckModeration( receipt ); } catch ( Exception ) { accepted = false; }
			if ( accepted ) failures.Add( "Removal receipt changed security intent: " + action );
		}

		var check = new SBRegistryWire( "registry.mod", SuperuserJson.Parse( "{\"action\":\"dependents\",\"ids\":[\"arena\",\"kit\"]}" ), text, hash, viewer );
		foreach ( var body in new List<string> { "{}", "{\"dependents\":[null]}", "{\"dependents\":[\"a.b\"]}", "{\"dependents\":[\"duels\",\"duels\"]}",
			"{\"dependents\":[],\"dependentsTotal\":2,\"dependentsTruncated\":false}", "{\"dependents\":[],\"dependentsIncomplete\":\"no\"}" } )
		{
			var accepted = true;
			try { check.CheckModeration( SuperuserJson.Parse( body ) ); } catch ( Exception ) { accepted = false; }
			if ( accepted ) failures.Add( "Unsafe dependency preview: " + body );
		}
		foreach ( var body in new List<string> {
			"{\"action\":\"security\",\"target\":\"arena\",\"hash\":\"" + hash + "\",\"reason\":\"Unsafe\"}",
			"{\"action\":\"security\",\"target\":\"arena\",\"hash\":\"" + hash + "\",\"reason\":\"  \",\"security\":true}",
			"{\"action\":\"security\",\"target\":\"arena\",\"hash\":\"bad\",\"reason\":\"Unsafe\",\"security\":true}",
			"{\"action\":\"withdraw\",\"target\":\"arena\"}", "{\"action\":\"withdraw\",\"target\":\"arena\",\"hash\":\"" + hash + "\",\"security\":true}",
			"{\"action\":\"delete\",\"target\":\"arena\",\"reason\":\"Unsafe\",\"security\":true}",
			"{\"action\":\"purge\",\"target\":\"arena\",\"reason\":\"Unsafe\",\"security\":false}" } )
		{
			var accepted = true;
			try { new SBRegistryWire( "registry.mod", SuperuserJson.Parse( body ), text, hash, viewer ); } catch ( Exception ) { accepted = false; }
			if ( accepted ) failures.Add( "Unpinned or ambiguous removal: " + body );
		}
	}

	static void Moderation( List<string> failures, SuperuserRemoteText text, string hash )
	{
		const string viewer = "76561198000000001";
		var json = SuperuserJson.Parse( "{\"action\":\"ban\",\"scope\":\"publish\",\"reason\":\"α&viewer=other\",\"target\":\"user\"}" );
		var wire = new SBRegistryWire( "registry.mod", json, text, hash, viewer );
		var request = wire.Next();
		var payload = text.FromBase64Url( request.Query.Split( '&' )[0].Substring( 2 ) );
		var decoded = SuperuserJson.Parse( text.FromUtf8( payload, 0, payload.Length ) );
		if ( request.Op != "mod" || decoded["viewer"].GetValue<string>() != viewer || decoded["reason"].GetValue<string>() != "α&viewer=other"
			|| request.Query.Split( '&' ).Length != 2 || !request.Query.EndsWith( "&a=" + hash.Substring( 0, 16 ) ) )
			failures.Add( "A moderation request did not preserve the signed host identity and reason." );
		var refused = wire.Refusal( SuperuserJson.Parse( "{\"error\":\"Spam\",\"banned\":true,\"role\":\"\"}" ) );
		if ( !refused["banned"].GetValue<bool>() || refused["role"].GetValue<string>() != "" || refused["error"].GetValue<string>() != "Spam" )
			failures.Add( "Lost the registry ban notice or stale role invalidation." );
		var forged = false;
		try { new SBRegistryWire( "registry.mod", SuperuserJson.Parse( "{\"action\":\"staff\",\"viewer\":\"76561199542962865\"}" ), text, hash, viewer ); }
		catch ( Exception ) { forged = true; }
		if ( !forged ) failures.Add( "The client selected the moderation principal." );
		var automatic = new SBRegistryWire( "registry.history", SuperuserJson.Parse( "{\"id\":\"example\",\"page\":0}" ), text, hash );
		var manual = new SBRegistryWire( "registry.history", SuperuserJson.Parse( "{\"id\":\"example\",\"page\":0}" ), text, hash, viewer );
		if ( automatic.Next().Query.Contains( "viewer=" ) || !manual.Next().Query.Contains( "&viewer=" + viewer + "&a=" ) )
			failures.Add( "Human and scheduled registry checks used the same viewer identity." );
	}

 	static void Reviews( List<string> failures, SuperuserRemoteText text, string hash )
 	{
 		var request = SuperuserJson.Parse( "{\"id\":\"review\",\"filter\":\"down\",\"sort\":\"newest\",\"page\":0}" );
 		var feed = new SBRegistryWire( "registry.reviews", request, text, hash );
 		if ( feed.Next().Op != "reviews" || feed.Next().Query != "id=review&filter=down&sort=newest&page=0&a=" + hash.Substring( 0, 16 ) )
 			failures.Add( "Review query lost a filter, sort, page or registry account." );
 		var page = SuperuserJson.Parse( "{\"id\":\"review\",\"count\":1,\"total\":2,\"items\":[{\"key\":\"0123456789abcdef0123456789abcdef\",\"author\":\"Alex\",\"version\":\"1.2.0\",\"at\":1796000000000,\"positive\":false,\"text\":\"A\\nB\",\"helpful\":3,\"voted\":true,\"mine\":false}],\"own\":null}" );
 		feed.CheckReviews( page );
 		var item = page["items"][0] as JsonObject;
 		item["positive"] = JsonValue.Create( true );
 		RejectReceipt( failures, feed, page, "Review escaped its requested filter." );
 		item["positive"] = JsonValue.Create( false );
 		item["at"] = JsonValue.Create( 253402300800000L );
 		RejectReceipt( failures, feed, page, "Out-of-range review date reached the renderer." );
 		var review = SuperuserJson.Parse( "{\"id\":\"review\",\"vote\":\"up\",\"text\":\"  α&vote=down\\n<tag>  \"}" );
 		review["hash"] = JsonValue.Create( hash );
 		var write = new SBRegistryWire( "registry.review", review, text, hash );
 		var encoded = text.Base64Url( text.Utf8( "α&vote=down\n<tag>" ) );
 		if ( write.Next().Op != "review" || write.Next().Query != "id=review&hash=" + hash + "&vote=up&text=" + encoded + "&a=" + hash.Substring( 0, 16 ) )
 			failures.Add( "Untrusted review text escaped the signed release query." );
 		var rating = SuperuserJson.Parse( "{\"id\":\"review\",\"up\":1,\"down\":0,\"vote\":1,\"favorite\":true,\"stars\":0,\"favorites\":1,\"reviews\":1}" );
 		rating["hash"] = JsonValue.Create( hash );
 		write.CheckReviews( rating );
 		rating["hash"] = JsonValue.Create( SBRegistryWire.Hash( text, "other" ) );
 		RejectReceipt( failures, write, rating, "Review receipt substituted a different pin." );
 		review["text"] = JsonValue.Create( new string( 'a', 769 ) );
 		var rejected = false;
 		try { new SBRegistryWire( "registry.review", review, text, hash ); } catch ( Exception ) { rejected = true; }
 		if ( !rejected ) failures.Add( "Oversized review sent to the registry." );
 		var vote = SuperuserJson.Parse( "{\"id\":\"review\",\"key\":\"0123456789abcdef0123456789abcdef\",\"enabled\":true}" );
 		var helpful = new SBRegistryWire( "registry.helpful", vote, text, hash );
 		var receipt = SuperuserJson.Parse( "{\"id\":\"review\",\"key\":\"0123456789abcdef0123456789abcdef\",\"helpful\":1,\"voted\":true}" );
 		helpful.CheckReviews( receipt );
 		receipt["key"] = JsonValue.Create( hash.Substring( 0, 32 ) );
 		RejectReceipt( failures, helpful, receipt, "Helpful vote applied to another review." );
 		var data = SuperuserJson.Parse( "{\"id\":\"review\",\"title\":\"Review\",\"version\":\"1.2.0\",\"minSuperuser\":\"0.1.0\",\"author\":\"Alex\",\"description\":\"\",\"category\":\"ui\",\"verified\":true,\"capabilities\":[],\"subscribed\":false,\"subscribers\":4,\"mine\":false,\"analytics\":true,\"published\":1796000000000,\"up\":3,\"down\":1,\"vote\":0,\"stars\":0,\"favorite\":false,\"favorites\":2,\"reviews\":3}" );
 		data["hash"] = JsonValue.Create( hash );
 		var entry = new SBRegistryEntry( data );
 		if ( entry.Mine || !entry.Analytics || entry.Favorites != 2 || entry.Reviews != 3 || entry.Published != 1796000000000L )
 			failures.Add( "Admin access changed publisher identity or lost metadata." );
 		entry.UpdateSubscription( SuperuserJson.Parse( "{\"subscribed\":false,\"subscribers\":4,\"mine\":false}" ) );
 		if ( entry.Analytics ) failures.Add( "An older registry retained admin analytics access." );
 		var series = SuperuserJson.Parse( "{\"visitors\":2,\"subscribers\":1,\"uniqueSubscribers\":2,\"favorites\":0,\"uniqueFavorites\":0,\"up\":0,\"down\":0,\"days\":[{\"date\":\"2026-12-06\",\"visitors\":2,\"ratings\":0,\"positive\":0,\"subscribers\":2,\"cumulative\":2,\"retained\":1}]}" );
 		if ( new SBRegistrySeries( series ).Retained[0] != 1 ) failures.Add( "Retention was not bound to the signup cohort." );
 		series["days"][0]["retained"] = JsonValue.Create( 3 );
 		rejected = false;
 		try { new SBRegistrySeries( series ); } catch ( Exception ) { rejected = true; }
 		if ( !rejected ) failures.Add( "Retention exceeded its cohort." );
 	}
 
 	static void RejectReceipt( List<string> failures, SBRegistryWire request, JsonObject result, string message )
 	{
		try
		{
			if ( request.Operation == "publish" ) request.Published( result );
			else request.CheckReviews( result );
		}
 		catch ( Exception ) { return; }
 		failures.Add( message );
 	}
 
	static void Publication( List<string> failures, SuperuserRemoteText text, string author )
	{
		var input = SuperuserJson.Parse( "{\"id\":\"review\",\"category\":\"ui\",\"source\":\"module \\\"review\\\" {}\"}" );
		var update = new SBRegistryWire( "registry.publish", input, text, author );
		var release = SuperuserJson.Parse( "{\"ok\":true,\"done\":true,\"id\":\"review\",\"version\":\"1.0.1\"}" );
		release["hash"] = JsonValue.Create( update.Pin );
		if ( !update.Published( release ) ) failures.Add( "A published update was not final." );
		release["pending"] = JsonValue.Create( true );
		RejectReceipt( failures, update, release, "A pending submission claimed a release number." );

		// This bundle spans two pieces even after compression.
		input["source"] = JsonValue.Create( "module \"review\" {}\n//" + new string( 'x', 40 * 1024 ) );
		var submission = new SBRegistryWire( "registry.publish", input, text, author );
		var receipt = SuperuserJson.Parse( "{\"ok\":true,\"done\":true,\"pending\":true,\"id\":\"review\"}" );
		receipt["hash"] = JsonValue.Create( submission.Pin );
		RejectReceipt( failures, submission, receipt, "Review was reported before the final upload piece." );
		if ( submission.Published( SuperuserJson.Parse( "{\"ok\":true,\"done\":false}" ) ) ) failures.Add( "A piece acknowledgement completed the submission." );
		receipt["id"] = JsonValue.Create( "other" );
		RejectReceipt( failures, submission, receipt, "Review was accepted for a different module." );
		receipt["id"] = JsonValue.Create( "review" );
		receipt["hash"] = JsonValue.Create( update.Pin );
		RejectReceipt( failures, submission, receipt, "Review was accepted for a different source." );
		receipt["hash"] = JsonValue.Create( submission.Pin );
		if ( !submission.Published( receipt ) ) failures.Add( "A matching pending receipt required another upload piece." );
	}

	static void Manifest( List<string> failures, SuperuserRemoteText text, string author )
	{
		var files = new Dictionary<string, string>();
		files["z.sbreen"] = "fail";
		files["main.sbreen"] = "#literal\r\n";
		files["a.sbreen"] = "";
		var source = SBCompiler.Join( files );
		var input = SuperuserJson.Parse( "{\"id\":\"review\",\"category\":\"ui\"}" );
		input["source"] = JsonValue.Create( source );
		var publish = new SBRegistryWire( "registry.publish", input, text, author );
		publish.Map( files );
		var reply = publish.Refusal( SuperuserJson.Parse( "{\"error\":\"bad declaration\",\"diagnostics\":[{\"line\":4,\"column\":2,\"message\":\"invalid\",\"severity\":\"error\"}]}" ) );
		var issue = reply["diagnostics"][0];
		if ( issue["file"].GetValue<string>() != "z.sbreen" || issue["line"].GetValue<int>() != 1 || issue["column"].GetValue<int>() != 2 )
			failures.Add( "Remote diagnostic did not account for CRLF, empty files and the canonical separator." );
		var result = SuperuserJson.Parse( "{\"manifest\":[{\"name\":\"main.sbreen\",\"length\":10},{\"name\":\"a.sbreen\",\"length\":0},{\"name\":\"z.sbreen\",\"length\":4}]}" );
		var restored = SBRegistryWire.Unpack( result, source );
		if ( restored["main.sbreen"] != files["main.sbreen"] || restored["a.sbreen"] != "" || restored["z.sbreen"] != "fail" ) failures.Add( "File boundaries were lost." );
		var rejected = false;
		try { SBRegistryWire.Unpack( result, source.Replace( "\n\n\n", "\nX\n" ) ); } catch ( Exception ) { rejected = true; }
		if ( !rejected ) failures.Add( "A manifest concealed a non-newline separator." );
	}
}
