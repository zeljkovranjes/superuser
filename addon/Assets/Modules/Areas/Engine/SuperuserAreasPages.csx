/// <summary>
/// The Area Manager's menu lists, a page at a time (the host checked areas.manage): areas.list (every area with what it
/// restricts), areas.area (one area whole: shape facts, texts and rules), areas.choices (ranks, teams, game mounts and
/// other areas, for the pickers; key ranks|teams|mounts|tools|weapons|areas).
/// </summary>
public static class SuperuserAreasPages
{
	public const string ChoiceList = "areas.choices";
	const int PageSize = 20;
	const int MostMounts = 128;
	public const int ChoicesPerItem = 128;
	const int MostChoiceText = 40000;

	public static string Page( Connection caller, string list, string key, string search, int page )
	{
		var net = SuperuserAreasNet.Find( Game.ActiveScene );
		if ( net is null ) return Wrap( new JsonArray(), 0 );
		var areas = net.Areas;
		var query = (search ?? "").Trim().ToLowerInvariant();
		if ( list == SuperuserAreas.ListName ) return Areas( areas, query, Math.Max( 0, page ) );
		if ( list == SuperuserAreas.AreaList ) return One( areas, key ?? "" );
		if ( list == ChoiceList ) return Choices( areas, key ?? "", query );
		return null;
	}

	static string Wrap( JsonArray items, int count )
	{
		var root = new JsonObject();
		root["count"] = JsonValue.Create( count );
		root["items"] = items;
		return root.ToJsonString();
	}

	static string Areas( SuperuserAreas areas, string query, int page )
	{
		var items = new JsonArray();
		var matched = 0;
		var set = areas.Set;
		for ( var i = 0; i < set.Count; i++ )
		{
			var local = i < set.Local.Count;
			SuperuserAreaVolume volume = local ? set.Local[i] : set.Legacy[i - set.Local.Count];
			var summary = volume.Rules.Summary();
			if ( query != "" && !volume.Name.ToLowerInvariant().Contains( query ) && !summary.ToLowerInvariant().Contains( query ) ) continue;
			if ( matched >= page * PageSize && items.Count < PageSize ) items.Add( Row( areas, volume, local, summary ) );
			matched++;
		}
		return Wrap( items, matched );
	}

	static JsonObject Row( SuperuserAreas areas, SuperuserAreaVolume volume, bool local, string summary )
	{
		var item = new JsonObject();
		item["name"] = JsonValue.Create( volume.Name );
		item["colour"] = JsonValue.Create( volume.Colour );
		item["enabled"] = JsonValue.Create( volume.Enabled );
		item["local"] = JsonValue.Create( local );
		item["points"] = JsonValue.Create( volume.IsBox ? 4 : volume.Count );
		item["height"] = JsonValue.Create( (int)MathF.Round( volume.Ceiling - volume.Floor ) );
		item["rules"] = JsonValue.Create( summary );
		item["message"] = JsonValue.Create( volume.Message );
		item["editing"] = JsonValue.Create( areas.Builder.Drafted( volume.Name ) is not null );
		return item;
	}

	static string One( SuperuserAreas areas, string name )
	{
		var items = new JsonArray();
		var volume = areas.Set.Named( name );
		if ( volume is not null )
		{
			var item = volume.Write();
			item["local"] = JsonValue.Create( areas.Set.IsLocal( name ) );
			item["editing"] = JsonValue.Create( areas.Builder.Drafted( name ) is not null );
			item["teamTitle"] = JsonValue.Create( areas.Teams is null ? "" : areas.Teams.Title() ?? "" );
			items.Add( item );
		}
		return Wrap( items, items.Count );
	}

	static string Choices( SuperuserAreas areas, string key, string query )
	{
		var names = new List<string>();
		var titles = new List<string>();
		if ( key == "ranks" )
			foreach ( var rank in Superuser.Ranks() ) { names.Add( rank ); titles.Add( rank ); }
		else if ( key == "teams" && areas.Teams is not null ) Teams( areas.Teams, names, titles );
		else if ( key == "mounts" ) Mounts( names, titles );
		else if ( key == "tools" || key == "weapons" )
		{
			if ( areas.GameSupport is not null ) names = areas.GameSupport.Choices( key == "tools" ) ?? names;
			titles = names;
		}
		else if ( key == "areas" )
			foreach ( var name in areas.Set.Names() ) { names.Add( name ); titles.Add( name ); }
		// Every choice in one answer: up to ChoicesPerItem ids an item, as many items as a page holds, within the
		// host's answer size (so hundreds of areas or mounts all reach the dropdowns, which search them)
		var items = new JsonArray();
		JsonArray ids = null;
		var size = 0;
		for ( var i = 0; i < names.Count; i++ )
		{
			if ( query != "" && !names[i].Contains( query ) && !titles[i].ToLowerInvariant().Contains( query ) ) continue;
			if ( size + names[i].Length + 3 > MostChoiceText ) break;
			if ( ids is null || ids.Count >= ChoicesPerItem )
			{
				if ( items.Count >= PageSize ) break;
				ids = new JsonArray();
				var item = new JsonObject();
				item["ids"] = ids;
				items.Add( item );
			}
			ids.Add( JsonValue.Create( names[i] ) );
			size += names[i].Length + 3;
		}
		return Wrap( items, items.Count );
	}

	static void Teams( SuperuserAreaTeams teams, List<string> names, List<string> titles )
	{
		List<string> all;
		try { all = teams.Teams() ?? new List<string>(); }
		catch ( Exception ) { return; }
		for ( var i = 0; i < all.Count && i < 256; i++ )
		{
			var team = (all[i] ?? "").ToLowerInvariant();
			if ( !SuperuserKey.IsValid( team ) ) continue;
			names.Add( "team:" + team );
			titles.Add( all[i] );
		}
	}

	/// <summary>The game mounts installed on the host, as list entries (mount:&lt;ident&gt;) and their names.</summary>
	public static void Mounts( List<string> names, List<string> titles )
	{
		if ( TypeLibrary.GetType( "Sandbox.Mounting.Directory" ) is null ) return;
		Sandbox.Mounting.MountInfo[] all;
		try { all = Sandbox.Mounting.Directory.GetAll(); }
		catch ( Exception ) { return; }
		if ( all is null ) return;
		var seen = 0;
		foreach ( var info in all )
		{
			if ( ++seen > MostMounts ) break;
			var ident = (info.Ident ?? "").ToLowerInvariant();
			if ( !info.Available || !SuperuserKey.IsValid( ident ) ) continue;
			names.Add( "mount:" + ident );
			titles.Add( info.Title ?? ident );
		}
	}
}
