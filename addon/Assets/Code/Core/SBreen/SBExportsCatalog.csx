/// <summary>Calls between modules. The provider answers with text and never sees or borrows the caller's authority.</summary>
public static class SBExportsCatalog
{
	public static void Load()
	{
		SBCatalog.Add( "exports.call", "reference:string data:string", "string", "any",
			"Ask another module now and get its answer. Reference: \"id@1.0.0+/topic\" for that release or a newer 1.x, or an exact version without the plus. Up to 1024 characters each way. Empty when it does not answer. At most 8 calls per handler." );
		SBCatalog.Add( "exports.callFor", "reference:string target:player data:string", "string", "any",
			"The same as exports.call, about one visible player. Empty when the player is hidden or gone." );
		SBCatalog.Add( "exports.has", "reference:string", "bool", "any", "Whether the declared provider is running and offers this topic." );
		SBCatalog.Add( "exports.trusts", "modules:string sender:string", "bool", "any",
			"Whether a comma-separated list of modules covers this sender. Write id@1.0.0+ to keep trusting its 1.x updates, or id@1.0.0 for that release only." );
		SBCatalog.Event( "exports.request", "sender:string topic:string data:string",
			"Another module called one of your topics. sender is its id@version. Answer with exports.answer. No caller authority." );
		SBCatalog.Event( "exports.requestFor", "sender:string target:player topic:string data:string",
			"Another module asked about this player. Answer with exports.answer. No caller authority." );
		SBCatalog.Add( "exports.answer", "topic:string value:string", "void", "exports",
			"Offer a literal topic and answer the current request for it. Up to 1024 characters. The first answer wins, and other topics are ignored." );
	}

	/// <summary>sender is the host-made id@version of a request, so a module cannot choose it.</summary>
	public static bool Trusts( string modules, string sender )
	{
		var from = sender.Split( '@' );
		if ( from.Length != 2 || !SBRegistryWire.Version( from[1] ) ) return false;
		foreach ( var entry in modules.Split( ',' ) )
		{
			var parts = entry.Trim().Split( '@' );
			if ( parts.Length == 2 && parts[0] == from[0] && SBHooks.Pin( parts[1] ) && SBHooks.Satisfies( parts[1], from[1] ) ) return true;
		}
		return false;
	}
}
