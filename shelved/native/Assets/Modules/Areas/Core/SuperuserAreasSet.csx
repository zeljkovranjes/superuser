/// <summary>
/// The areas in force: areas saved without a map (the older areas.volumes file, typed with /area add, used on every
/// map) and this map's own areas (drawn in the builder, one file per map, also holding the imported prop-free zones).
/// Overlaps: for a player's position each rule is decided by the smallest enabled area that has that rule on and holds
/// the position; on equal size this map's areas win over older ones, then the one saved later. An object's bounds
/// (props) are refused by any area it touches that refuses it, as prop-free zones were.
/// </summary>
public sealed class SuperuserAreasSet
{
	public const string LegacyFile = "areas.volumes";
	public const int MaxLegacy = 4096;
	public const int MaxPerMap = 256;
	public const int MaxMap = 512;

	public string Map { get; private set; } = "";
	public List<SuperuserAreaVolume> Legacy { get; private set; } = new List<SuperuserAreaVolume>();
	public List<SuperuserAreaVolume> Local { get; private set; } = new List<SuperuserAreaVolume>();
	/// <summary>Whether this map's prop-free zones were brought in (the map file says so; it happens once).</summary>
	public bool Imported { get; private set; }
	public int Count => Legacy.Count + Local.Count;
	/// <summary>Areas that are on and do something (a rule or an entry message): none means the server has nothing to check.</summary>
	public int Watched { get; private set; }
	public bool GuardsProps { get; private set; }
	public bool GuardsPlayers { get; private set; }

	/// <summary>The module file of one map's areas.</summary>
	public static string MapFile( string map )
		=> "areas.map_" + SuperuserSha256.Hex( JsonValue.Create( map ).ToJsonString() ).Substring( 0, 32 );

	/// <summary>The areas of the older file ({"volumes":[…]}); none when it was never written.</summary>
	public static List<SuperuserAreaVolume> ReadLegacy( string text )
	{
		var volumes = new List<SuperuserAreaVolume>();
		if ( text is null ) return volumes;
		var items = SuperuserJson.Array( SuperuserJson.Parse( text ), "volumes", MaxLegacy, "areas" );
		for ( var i = 0; i < items.Count; i++ ) volumes.Add( SuperuserAreaVolume.Read( SuperuserJson.Item( items, i, "area" ) ) );
		return volumes;
	}

	/// <summary>One map's areas ({"map","areas":[…]}); none when it was never written. Refuses another map's file.</summary>
	public static List<SuperuserAreaVolume> ReadMap( string text, string map )
	{
		var volumes = new List<SuperuserAreaVolume>();
		if ( text is null ) return volumes;
		var data = SuperuserJson.Parse( text );
		if ( SuperuserJson.Text( data, "map", MaxMap, "areas" ) != map ) throw new Exception( "The area file belongs to another map." );
		var items = SuperuserJson.Array( data, "areas", MaxPerMap, "areas" );
		for ( var i = 0; i < items.Count; i++ )
		{
			var volume = SuperuserAreaVolume.Read( SuperuserJson.Item( items, i, "area" ) );
			if ( Index( volumes, volume.Name ) >= 0 ) throw new Exception( "Two areas are named " + volume.Name + "." );
			volumes.Add( volume );
		}
		return volumes;
	}

	/// <summary>Whether a map file says its prop-free zones were brought in already.</summary>
	public static bool WasImported( string text )
	{
		if ( text is null ) return false;
		var data = SuperuserJson.Parse( text );
		return data["propzones"] is not null && data["propzones"].GetValue<bool>();
	}

	public static string PackLegacy( List<SuperuserAreaVolume> volumes )
	{
		var items = new JsonArray();
		for ( var i = 0; i < volumes.Count; i++ ) items.Add( Item( volumes, i ).Write() );
		var root = new JsonObject();
		root["volumes"] = items;
		return root.ToJsonString();
	}

	public static string PackMap( string map, List<SuperuserAreaVolume> volumes, bool imported )
	{
		var items = new JsonArray();
		for ( var i = 0; i < volumes.Count; i++ ) items.Add( Item( volumes, i ).Write() );
		var root = new JsonObject();
		root["map"] = JsonValue.Create( map );
		root["areas"] = items;
		if ( imported ) root["propzones"] = JsonValue.Create( true );
		return root.ToJsonString();
	}

	static SuperuserAreaVolume Item( List<SuperuserAreaVolume> volumes, int index ) => volumes[index];

	/// <summary>A separate copy (for a change that is saved before it is used).</summary>
	public static SuperuserAreaVolume Clone( SuperuserAreaVolume volume )
		=> SuperuserAreaVolume.Read( SuperuserJson.Parse( volume.Write().ToJsonString() ) );

	public void UseLegacy( List<SuperuserAreaVolume> volumes )
	{
		Legacy = volumes;
		Recount();
	}

	public void UseMap( string map, List<SuperuserAreaVolume> volumes, bool imported )
	{
		Map = map ?? "";
		Local = volumes;
		Imported = imported;
		Recount();
	}

	void Recount()
	{
		GuardsProps = false;
		GuardsPlayers = false;
		Watched = 0;
		for ( var i = 0; i < Count; i++ )
		{
			var area = At( i );
			if ( !area.Active ) continue;
			Watched++;
			if ( area.Rules.Active( SuperuserAreaRules.Props ) is not null ) GuardsProps = true;
			if ( area.Rules.Active( SuperuserAreaRules.Safe ) is not null ) GuardsPlayers = true;
		}
	}

	// Areas by one index: this map's first, then the older ones
	SuperuserAreaVolume At( int index ) => index < Local.Count ? Item( Local, index ) : Item( Legacy, index - Local.Count );

	/// <summary>
	/// The area that decides rule <paramref name="kind"/> (<see cref="SuperuserAreaRules"/>.Entry …) at a position, or
	/// null; with kind -1, the area the position counts as being in (for messages): the smallest active one.
	/// </summary>
	public SuperuserAreaVolume Winner( int kind, float x, float y, float z )
	{
		SuperuserAreaVolume best = null;
		var bestSize = 0f;
		var bestLocal = false;
		var total = Count;
		for ( var i = 0; i < total; i++ )
		{
			var volume = At( i );
			if ( !volume.Enabled || (kind >= 0 ? volume.Rules.Active( kind ) is null : !volume.Active) ) continue;
			if ( !volume.Contains( x, y, z ) ) continue;
			var size = volume.Size();
			var local = i < Local.Count;
			// Smaller wins; equal: this map's over older, then the later one (an older area is never later than a local one)
			if ( best is not null && (size > bestSize || (size == bestSize && bestLocal && !local)) ) continue;
			best = volume;
			bestSize = size;
			bestLocal = local;
		}
		return best;
	}

	/// <summary>
	/// The first area that refuses a prop of <paramref name="model"/> owned by a player of these ranks and team, whose
	/// bounds run from (x0,y0,z0) to (x1,y1,z1); with <paramref name="clearing"/>, only areas that also move props out.
	/// </summary>
	public SuperuserAreaVolume PropRefusal( float x0, float y0, float z0, float x1, float y1, float z1, List<string> ranks, string team, string model, bool clearing )
	{
		var total = Count;
		for ( var i = 0; i < total; i++ )
		{
			var volume = At( i );
			if ( !volume.Enabled ) continue;
			var rule = volume.Rules.Active( SuperuserAreaRules.Props );
			if ( rule is null || (clearing && !rule.Clear) ) continue;
			if ( !volume.Overlaps( x0, y0, z0, x1, y1, z1 ) || !rule.Applies( ranks, team ) || !rule.Restricts( model, model ) ) continue;
			return volume;
		}
		return null;
	}

	/// <summary>The area with this exact name, this map's first; null when there is none.</summary>
	public SuperuserAreaVolume Named( string name )
	{
		var index = Index( Local, name );
		if ( index >= 0 ) return Item( Local, index );
		index = Index( Legacy, name );
		return index >= 0 ? Item( Legacy, index ) : null;
	}

	public bool IsLocal( string name ) => Index( Local, name ) >= 0;

	public static int Index( List<SuperuserAreaVolume> volumes, string name )
	{
		for ( var i = 0; i < volumes.Count; i++ )
			if ( Item( volumes, i ).Name == name ) return i;
		return -1;
	}

	/// <summary>
	/// A new list without the named area, with <c>replacement</c> (when given) at the end, or in the old one's place when
	/// <c>inPlace</c>.
	/// </summary>
	public static List<SuperuserAreaVolume> Replace( List<SuperuserAreaVolume> volumes, string name, SuperuserAreaVolume replacement, bool inPlace )
	{
		var next = new List<SuperuserAreaVolume>();
		var placed = false;
		for ( var i = 0; i < volumes.Count; i++ )
		{
			var volume = Item( volumes, i );
			if ( volume.Name != name ) next.Add( volume );
			else if ( inPlace && replacement is not null && !placed )
			{
				next.Add( replacement );
				placed = true;
			}
		}
		if ( replacement is not null && !placed ) next.Add( replacement );
		return next;
	}

	/// <summary>
	/// The list with copies of the named areas changed by <paramref name="change"/> (in their places); areas it doesn't
	/// hold are skipped. Throws "name: why" when a change is refused; the list given is never changed.
	/// </summary>
	public static List<SuperuserAreaVolume> Changed( List<SuperuserAreaVolume> volumes, List<string> names, System.Func<SuperuserAreaVolume, string> change )
	{
		var next = volumes;
		for ( var i = 0; i < names.Count; i++ )
		{
			var name = names[i];
			var index = Index( volumes, name );
			if ( index < 0 ) continue;
			var copy = Clone( Item( volumes, index ) );
			var problem = change.Invoke( copy );
			if ( problem is not null ) throw new Exception( name + ": " + problem );
			next = Replace( next, name, copy, true );
		}
		return next;
	}

	/// <summary>Names the menu can suggest (lowercase keys), sorted, each once.</summary>
	public List<string> Names()
	{
		var names = new List<string>();
		for ( var i = 0; i < Count && names.Count < SuperuserArgumentDescriptor.MaximumChoices; i++ )
		{
			var name = At( i ).Name;
			if ( SuperuserAreaVolume.NameProblem( name ) is null && !names.Contains( name ) ) names.Add( name );
		}
		names.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		return names;
	}
}
