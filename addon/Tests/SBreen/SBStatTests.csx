public static class SBStatTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Contracts( failures );
		Profiles( failures );
		Bulk( failures );
		Wire( failures );
		return failures;
	}

	static void Contracts( List<string> failures )
	{
		const string module = "module \"balance\" {} ";
		const string command = "command \"change\"(action:string,id:string,key:string,percent:number){perm:\"balance.manage\"; if action==\"bulk\" {stats.scale(id,key,percent);return;} stats.save(id);}";
		const string view = "ui.statEditor(\"weapons\",\"change\",\"Item\",\"Test\",[\"Original\",\"Custom\"],[[\"Power\",\"damage\"]],[[\"Output\",\"damage count:1 * delay /\"]],[[\"Power\",\"damage\"]],-50,100,perm:\"balance.manage\");";
		var program = SBCompiler.Compile( module + command + view );
		var node = SBViewWire.Tree( program, new Dictionary<string, string>() )[0].Children[0];
		var config = SBStatConfig.Read( node );
		const string lookup = "command \"lookup\"(id:string){perm:\"balance.manage\"; print(id);}";
		var current = SBCompiler.Compile( module + command + view + lookup );
		var altered = SBCompiler.Compile( module + command + view + lookup.Replace( "print(id)", "stats.save(id)" ) );
		altered.Version = "1.0.1";
		if ( SBUpdates.Review( current, altered ) == "" ) failures.Add( "A subscribed module silently turned a lookup into a stat mutation." );
		if ( config.Command != "balance.change" || config.MinPercent != -50 || config.Metrics["Output"] != "damage count:1 * delay /" )
			failures.Add( "Stat controls lost their signed bounds, local action or derived formula." );
		foreach ( var invalid in new[] { command, command + view + view, command + view.Replace( "balance.manage", "balance.read" ),
			"on(\"stats.changed\")(op,id,profile){print(id);}",
			command + view.Replace( "damage count:1 * delay /", "damage +" ), command + view.Replace( "Custom", "original" ),
			command.Replace( "stats.save(id);", "while false {stats.give(id);}" ) + view,
			command.Replace( "stats.save(id);", "players.slay(caller);" ) + view,
			"on(\"join\")(who){stats.give(who.id);}", "command \"bad\"(key:string){perm:\"balance.read\";print(stats.count(key));}" } )
		{
			var files = new Dictionary<string, string>();
			files["main.sbreen"] = module + invalid;
			if ( SBCompiler.Project( files ).Program is not null ) failures.Add( "Accepted unbound, unsafe or malformed catalog operations: " + invalid );
		}
	}

	static SBStatItem Item( string id, string category )
	{
		var item = new SBStatItem { Id = id, Name = "Workshop", Category = category, Icon = id };
		item.Fields.Add( new SBStatField { Id = "primary.hit", Key = "damage", Kind = "number", Label = "Damage", Default = "20", Min = 0, Max = 100 } );
		item.Fields.Add( new SBStatField { Id = "dynamic.count", Key = "count", Kind = "integer", Default = "5", Min = 1, Max = 10 } );
		item.Fields.Add( new SBStatField { Id = "secondary.rapid", Key = "rapid", Kind = "bool", Default = "false" } );
		item.Fields.Add( new SBStatField { Id = "dynamic.mode", Key = "mode", Kind = "choice", Default = "A", Choices = new List<string> { "A", "B" } } );
		return item;
	}

	static void Profiles( List<string> failures )
	{
		var item = Item( "org.pack/gear/blaster.prefab", "Special" );
		var catalog = new Dictionary<string, SBStatItem>();
		catalog.Add( item.Id, item );
		var names = new List<string> { "Original", "Test" };
		var book = SBStatBook.Load( names, null );
		var patch = new Dictionary<string, string>();
		patch.Add( "primary.hit", "30.00" );
		patch.Add( "secondary.rapid", "true" );
		patch.Add( "dynamic.count", "5" );
		book.Current.Patch( item, patch );
		var draft = book.Draft( "copy", "Hard" );
		draft = draft.Draft( "save", item.Id );
		patch.Clear();
		patch.Add( "primary.hit", "20.0" );
		draft.Current.Patch( item, patch );
		if ( draft.Current.Changes[item.Id].Count != 1 || draft.Current.Changes[item.Id]["secondary.rapid"] != "true" || book.Current.Value( item.Id, item.Fields[0] ) != "30" )
			failures.Add( "Field reset retained a default value, erased siblings or modified an inactive profile." );
		var restored = SBStatBook.Load( names, draft.Save() );
		item.Fields[0].Default = "24";
		item.Fields[1].Default = "7";
		var live = restored.Live( catalog );
		if ( restored.Active != "Hard" || live.Value( item.Id, item.Fields[0] ) != "24" || live.Value( item.Id, item.Fields[1] ) != "7" )
			failures.Add( "Untouched properties did not follow a Workshop update." );
		catalog.Clear();
		restored = restored.Draft( "select", "Original" );
		if ( restored.Live( catalog ).Changes.Count != 0 ) failures.Add( "Unregistered item remained live." );
		catalog.Add( item.Id, item );
		if ( restored.Live( catalog ).Changes[item.Id]["primary.hit"] != "30" ) failures.Add( "Re-mount lost a changed property." );
		item.Fields[0].Default = "30";
		restored.Rebase( catalog );
		item.Fields[0].Default = "32";
		if ( SBStatBook.Load( names, restored.Save() ).Current.Value( item.Id, item.Fields[0] ) != "32" ) failures.Add( "An obsolete override pinned an old provider default." );
		var reset = restored.Draft( "reset", item.Id );
		reset.Current.Changes.Remove( item.Id );
		if ( SBStatBook.Load( names, reset.Save() ).Live( catalog ).Changes.Count != 0 || restored.Current.Changes.Count == 0 ) failures.Add( "Reset leaked into a previous snapshot or failed to survive reload." );
		foreach ( var invalid in new[] { "NaN", "1e1", "-1", "101", "Infinity" } ) if ( item.Fields[0].Valid( invalid ) ) failures.Add( "Invalid scalar accepted: " + invalid );
		if ( item.Fields[1].Valid( "1.5" ) || item.Fields[2].Valid( "yes" ) || item.Fields[3].Valid( "C" ) ) failures.Add( "Scalar type or choice restrictions bypassed." );
	}

	static void Bulk( List<string> failures )
	{
		var items = new List<SBStatItem> { Item( "alpha", "Special" ), Item( "beta", "Other" ) };
		var previous = SBStatBook.Load( new List<string> { "Live" }, null );
		var draft = previous.Draft( "scale", "Special" );
		draft.Current.Scale( previous.Current, items, "Special", "damage,count", 10 );
		if ( draft.Current.Changes.ContainsKey( "beta" ) || draft.Current.Changes["alpha"]["primary.hit"] != "22" || draft.Current.Changes["alpha"]["dynamic.count"] != "6" )
			failures.Add( "Group scaling lost category, key or rounding semantics." );
		items[1].Fields[0].Max = 21;
		var rejected = false;
		try { draft.Draft( "scale", "" ).Current.Scale( draft.Current, items, "", "damage", 20 ); }
		catch ( Exception ) { rejected = true; }
		if ( !rejected || draft.Current.Changes["alpha"]["primary.hit"] != "22" ) failures.Add( "A failed bulk operation leaked partial changes." );
	}

	static void Wire( List<string> failures )
	{
		var item = Item( "pack.weapon", "Custom" );
		var profile = new SBStatProfile();
		var fields = new Dictionary<string, string>();
		fields.Add( "dynamic.mode", "B" );
		profile.Patch( item, SBStatWire.ReadFields( SuperuserJson.Parse( SBStatWire.Patch( fields ) ) ) );
		var data = SuperuserJson.Parse( SBStatWire.Export( profile.Changes ) );
		data["active"] = JsonValue.Create( "Live" );
		data["profiles"] = SuperuserJson.TextArray( new List<string> { "Live" } );
		data["binding"] = JsonValue.Create( "first" );
		var rows = new JsonArray();
		rows.Add( SBStatWire.Item( item ) );
		data["rows"] = rows;
		data["next"] = JsonValue.Create( 1 );
		var snapshot = new SBStatSnapshot();
		if ( SBStatWire.Append( snapshot, SuperuserJson.Parse( data.ToJsonString() ) ) != 1 || snapshot.Overrides[item.Id]["dynamic.mode"] != "B"
			|| !snapshot.Items[0].Field( "dynamic.mode" ).Valid( "B" ) ) failures.Add( "Catalog round-trip lost choices, deltas or pagination." );
		data["binding"] = JsonValue.Create( "second" );
		var stale = false;
		try { SBStatWire.Append( snapshot, data ); }
		catch ( Exception ) { stale = true; }
		if ( !stale || snapshot.Items.Count != 1 ) failures.Add( "A stale page mixed two catalog revisions." );
	}
}
