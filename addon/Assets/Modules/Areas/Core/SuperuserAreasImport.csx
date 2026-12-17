/// <summary>
/// Brings a map's prop-free zones (the Gameplay module's gameplay.zones_&lt;hash&gt; file) in as areas, once: each zone
/// becomes an area of the same outline, height and colour whose props rule refuses every prop and moves props already
/// inside out, for everyone, which is what the zone did. The zone file itself is only read, never changed.
/// </summary>
public static class SuperuserAreasImport
{
	public const int MaxZones = 32;

	/// <summary>The module file that held a map's prop-free zones.</summary>
	public static string ZoneFile( string map )
		=> "gameplay.zones_" + SuperuserSha256.Hex( JsonValue.Create( map ).ToJsonString() ).Substring( 0, 32 );

	/// <summary>
	/// The zones of <paramref name="text"/> as new areas, named as before (or "&lt;name&gt;-props" when an area already has
	/// that name). None for no file. Throws in plain words when the file is damaged or is another map's.
	/// </summary>
	public static List<SuperuserAreaVolume> PropZones( string text, string map, List<SuperuserAreaVolume> existing )
	{
		var areas = new List<SuperuserAreaVolume>();
		if ( text is null ) return areas;
		var data = SuperuserJson.Parse( text );
		if ( SuperuserJson.Text( data, "map", SuperuserAreasSet.MaxMap, "prop-free zones" ) != map ) throw new Exception( "The prop-free zone file belongs to another map." );
		var zones = SuperuserJson.Array( data, "zones", MaxZones, "prop-free zones" );
		for ( var i = 0; i < zones.Count; i++ )
		{
			var area = Zone( SuperuserJson.Item( zones, i, "prop-free zone" ) );
			if ( SuperuserAreasSet.Index( existing, area.Name ) >= 0 || SuperuserAreasSet.Index( areas, area.Name ) >= 0 ) area.Name = area.Name + "-props";
			if ( SuperuserAreasSet.Index( existing, area.Name ) >= 0 || SuperuserAreasSet.Index( areas, area.Name ) >= 0 ) continue;
			areas.Add( area );
		}
		return areas;
	}

	static SuperuserAreaVolume Zone( JsonObject data )
	{
		var name = SuperuserJson.Text( data, "name", 32, "prop-free zone" );
		var colour = SuperuserJson.Text( data, "colour", 7, "prop-free zone" );
		var height = SuperuserJson.Long( data, "height", "prop-free zone" );
		if ( SuperuserAreaVolume.NameProblem( name ) is not null || height < 16L || height > 16384L ) throw new Exception( "Invalid prop-free zone " + name + "." );
		var values = SuperuserJson.Longs( data, "points", MaxZones * 3, "prop-free zone" );
		if ( values.Count % 3 != 0 ) throw new Exception( "Incomplete prop-free zone point." );
		var area = SuperuserAreaVolume.Draft( name );
		// Zones reached 8 units below their lowest corner and their height above the highest
		var options = area.Options( colour + " " + height + " 8" );
		if ( options is not null ) throw new Exception( "Invalid prop-free zone " + name + ": " + options );
		for ( var i = 0; i < values.Count; i += 3 )
		{
			var problem = area.Add( (float)values[i], (float)values[i + 1], (float)values[i + 2] );
			if ( problem is not null ) throw new Exception( "Invalid prop-free zone " + name + ": " + problem );
		}
		if ( area.Problem() is not null ) throw new Exception( "Invalid prop-free zone " + name + ": " + area.Problem() );
		PropFree( area );
		return area;
	}

	/// <summary>Gives an area the prop-free rule: no props for anyone, props inside moved out.</summary>
	public static void PropFree( SuperuserAreaVolume area )
	{
		var rule = area.Rules.Get( "props" );
		rule.On = true;
		rule.Who = "everyone";
		rule.ListMode = "all";
		rule.Clear = true;
	}

	/// <summary>Whether an area is a prop-free zone (its props rule on, for everyone, every prop, moving them out).</summary>
	public static bool IsPropFree( SuperuserAreaVolume area )
	{
		var rule = area.Rules.Active( SuperuserAreaRules.Props );
		return rule is not null && rule.Who == "everyone" && rule.ListMode == "all" && rule.Clear;
	}
}
