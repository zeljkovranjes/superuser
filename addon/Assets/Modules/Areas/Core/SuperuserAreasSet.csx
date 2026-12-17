/// <summary>
/// The areas in force: areas saved without a map (the older areas.volumes file, typed with /area add, used on every
/// map) and this map's own areas (drawn in the builder, one file per map). Where they overlap, this map's areas win,
/// and within a file the later area wins. Reads and writes both file formats.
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
	public int Count => Legacy.Count + Local.Count;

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

	public static string PackLegacy( List<SuperuserAreaVolume> volumes )
	{
		var items = new JsonArray();
		for ( var i = 0; i < volumes.Count; i++ ) items.Add( Item( volumes, i ).Write() );
		var root = new JsonObject();
		root["volumes"] = items;
		return root.ToJsonString();
	}

	public static string PackMap( string map, List<SuperuserAreaVolume> volumes )
	{
		var items = new JsonArray();
		for ( var i = 0; i < volumes.Count; i++ ) items.Add( Item( volumes, i ).Write() );
		var root = new JsonObject();
		root["map"] = JsonValue.Create( map );
		root["areas"] = items;
		return root.ToJsonString();
	}

	static SuperuserAreaVolume Item( List<SuperuserAreaVolume> volumes, int index ) => volumes[index];

	public void UseLegacy( List<SuperuserAreaVolume> volumes )
	{
		Legacy = volumes;
	}

	public void UseMap( string map, List<SuperuserAreaVolume> volumes )
	{
		Map = map ?? "";
		Local = volumes;
	}

	/// <summary>The area a position is in, or null: this map's areas first, the later one where they overlap.</summary>
	public SuperuserAreaVolume At( float x, float y, float z )
	{
		for ( var i = Local.Count - 1; i >= 0; i-- )
		{
			var volume = Item( Local, i );
			if ( volume.Contains( x, y, z ) ) return volume;
		}
		for ( var i = Legacy.Count - 1; i >= 0; i-- )
		{
			var volume = Item( Legacy, i );
			if ( volume.Contains( x, y, z ) ) return volume;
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
	/// A new list without the named area, with <c>replacement</c> (when given) at the end, where it wins over overlaps,
	/// or in the old one's place when <c>inPlace</c>.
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

	/// <summary>Names the menu can suggest (lowercase keys), sorted, each once.</summary>
	public List<string> Names()
	{
		var names = new List<string>();
		for ( var i = 0; i < Local.Count + Legacy.Count && names.Count < SuperuserArgumentDescriptor.MaximumChoices; i++ )
		{
			var name = i < Local.Count ? Item( Local, i ).Name : Item( Legacy, i - Local.Count ).Name;
			if ( SuperuserAreaVolume.NameProblem( name ) is null && !names.Contains( name ) ) names.Add( name );
		}
		names.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		return names;
	}
}
