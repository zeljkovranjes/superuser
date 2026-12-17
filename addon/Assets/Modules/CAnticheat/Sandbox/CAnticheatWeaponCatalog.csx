/// <summary>
/// Sandbox's weapons for CAnticheat's weapon list: the spawn menu's entities in the Weapon category (Sandbox's own,
/// installed addons' and those a game mount provides), collected through Sandbox's own entity list the way its Weapons
/// tab filters them (scripts can't read the resource library). Each goes in the pack it comes from: the game mount it
/// needs, Sandbox's own content, or the addon it is named after (dnf_flamethrower: "dnf").
/// </summary>
public sealed class CAnticheatWeaponCatalog : CAnticheatWeaponFinder
{
	public override void Find( JsonArray found, int most )
	{
		var entities = new List<ScriptedEntity>();
		var source = new Sandbox.EntityListLocal();
		source.Category = "Weapon";
		System.Func<ScriptedEntity, bool> collect = entity =>
		{
			if ( entities.Count < most ) entities.Add( entity );
			return false;
		};
		source.Where = collect;
		source.LanguageChanged();
		source.Delete( true );
		for ( int i = 0; i < entities.Count && found.Count < most; i++ )
		{
			ScriptedEntity entity = entities[i];
			var row = Row( entity );
			if ( row is not null ) found.Add( row );
		}
	}

	static JsonObject Row( ScriptedEntity entity )
	{
		if ( entity is null || entity.Prefab is null ) return null;
		var path = entity.Prefab.ResourcePath ?? "";
		var key = CAnticheatWeapons.KeyOf( path, "" );
		if ( !CAnticheatWeapons.IsName( key ) ) return null;
		var row = new JsonObject();
		row["key"] = JsonValue.Create( key );
		row["title"] = JsonValue.Create( Sandbox.InventorySection.Localize( entity.Title ?? "" ) ?? "" );
		row["path"] = JsonValue.Create( path );
		row["icon"] = JsonValue.Create( entity.ResourcePath ?? "" );
		var mount = entity.RequiredMount ?? "";
		if ( mount != "" )
		{
			var game = Sandbox.Mounting.Directory.Get( mount );
			row["pack"] = JsonValue.Create( CAnticheatWeapons.PackId( "mount", mount ) );
			row["packTitle"] = JsonValue.Create( game is null ? mount : game.Title ?? mount );
			return row;
		}

		// Scripts can't read which package a resource came from (editor, 2026-12-17: "GetMember 'Package' is unavailable
		// on ScriptedEntity"), so an addon's weapon goes by its name: Sandbox's own, else the word before the first "_"
		row["pack"] = JsonValue.Create( CAnticheatWeapons.GuessPack( key, path ) );
		row["packTitle"] = JsonValue.Create( "" );
		return row;
	}
}
