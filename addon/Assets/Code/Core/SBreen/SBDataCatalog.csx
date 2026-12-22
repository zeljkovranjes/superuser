public static class SBDataCatalog
{
	public static void Load()
	{
		SBCatalog.Add( "data.get", "player:player field:string", "any", "any", "Read this module's declared player field or its default." );
		SBCatalog.Add( "data.set", "player:player field:string value:any", "any", "any", "Store up to 512 characters. Returns the saved value, unchanged on quota (491,520 characters for all players, 2 Mi characters/module, 256 writes/5 s)." );
		SBCatalog.Add( "data.add", "player:player field:string amount:any", "any", "any", "Add to a numeric field; returns its value, unchanged on quota. Range ±10^15." );
		SBCatalog.Add( "data.reset", "player:player field:string", "any", "any", "Restore the player default; returns the value, unchanged on quota." );
		SBCatalog.Add( "data.server", "field:string", "any", "any", "Read a module server field or its default." );
		SBCatalog.Add( "data.setServer", "field:string value:any", "any", "any", "Store up to 512 characters; returns the server value, unchanged on quota." );
		SBCatalog.Add( "data.addServer", "field:string amount:any", "any", "any", "Add to a numeric server field; returns its value, unchanged on quota. Range ±10^15." );
		SBCatalog.Event( "data.changed", "target:player field:string", "After a player field changes, coalesced per player and field each update." );
		SBCatalog.Event( "data.serverChanged", "field:string", "After a server field changes, coalesced per field each update." );
		SBCatalog.Add( "db.insert", "table:string", "int", "any", "Insert defaults and return a positive row ID; 0 at 2,048 rows or on quota." );
		SBCatalog.Add( "db.get", "table:string id:int column:string", "any", "any", "Read a typed column; missing rows fail." );
		SBCatalog.Add( "db.set", "table:string id:int column:string value:any", "any", "any", "Set up to 512 characters. Returns the value, unchanged on quota; missing rows fail." );
		SBCatalog.Add( "db.delete", "table:string id:int", "bool", "any", "Delete a row. False if missing or on write quota." );
		SBCatalog.Add( "db.has", "table:string id:int", "bool", "any", "True if the row still exists in this module's table." );
		SBCatalog.Add( "db.count", "table:string", "int", "any", "Number of live rows, at most 2,048." );
		SBCatalog.Add( "db.id", "table:string index:int", "int", "any", "ID at a zero-based insertion index, or 0 when absent." );
		var limit = " More than 32 find/next/top calls in five seconds stops the current handler.";
		SBCatalog.Add( "db.find", "table:string column:string value:any", "int", "any", "First matching row ID or 0. @index speeds up equality queries." + limit );
		SBCatalog.Add( "db.next", "table:string column:string value:any after:int", "int", "any", "Next matching row ID strictly after a row ID, or 0." + limit );
		SBCatalog.Add( "db.top", "table:string column:string index?:int", "int", "any", "Row ID by descending column, then lowest ID. Zero-based rank (default 0), or 0 if absent." + limit );
		SBCatalog.Add( "db.clear", "table:string", "int", "any", "Remove all rows and return how many, or 0 on quota. IDs are not reused." );
		SBCatalog.Add( "sync.get", "field:string", "any", "gui", "Read your replicated field, or a zero value when withheld." );
		SBCatalog.Add( "sync.server", "field:string", "any", "gui", "Read a replicated server field, or a zero value when withheld." );
		SBCatalog.Add( "sync.of", "player:player field:string", "any", "gui", "Read a visible player's replicated field, or a zero value when withheld." );
		SBCatalog.Add( "sync.set", "key:string value:any", "bool", "any", "Send transient GUI state to everyone, up to 64 keys of 512 characters. False on quota; declared names are forbidden." );
		SBCatalog.Add( "sync.setFor", "player:player key:string value:any", "bool", "any", "Send transient GUI state only to this player, up to 64 keys of 512 characters. False if offline or on quota." );
	}
}
