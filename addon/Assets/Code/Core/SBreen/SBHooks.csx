/// <summary>Static imports: an exact release, or "1.2.0+" for that release and newer ones with the same major version.
/// The unversioned id also goes into the regular lifecycle graph.</summary>
public static class SBHooks
{
	public static bool Pin( string pin ) => !string.IsNullOrEmpty( pin ) && SBRegistryWire.Version( pin.EndsWith( "+" ) ? pin.Substring( 0, pin.Length - 1 ) : pin );

	public static string Contract( SBProgram current, SBProgram next )
	{
		if ( current.Id != next.Id ) return "Unexpected module ID.";
		if ( SBRegistryWire.Newer( current.Version, next.Version ) || current.Version.Split( '.' )[0] != next.Version.Split( '.' )[0] ) return "";
		foreach ( var promise in current.Promises )
			if ( !next.Promises.Contains( promise ) ) return next.Id + " " + next.Version + " removes " + promise + ". Choose a release that keeps it.";
		return "";
	}

	public static bool Satisfies( string pin, string version )
	{
		if ( string.IsNullOrEmpty( pin ) ) return false;
		if ( !pin.EndsWith( "+" ) ) return pin == version && SBRegistryWire.Version( pin );
		var lowest = pin.Substring( 0, pin.Length - 1 );
		if ( !SBRegistryWire.Version( lowest ) || !SBRegistryWire.Version( version ) ) return false;
		return lowest.Split( '.' )[0] == version.Split( '.' )[0] && (lowest == version || SBRegistryWire.Newer( version, lowest ));
	}

	/// <summary>Whether "id@pin" names this running module.</summary>
	public static bool Names( string module, SBProgram provider )
	{
		var parts = module.Split( '@' );
		return parts.Length == 2 && parts[0] == provider.Id && Satisfies( parts[1], provider.Version );
	}

	/// <summary>The event this listener declared for a provider's hook, or null when it did not import that release.</summary>
	public static string Listener( SBProgram listener, SBProgram provider, string key )
	{
		if ( !listener.Imports.ContainsKey( provider.Id ) || !Satisfies( listener.Imports[provider.Id], provider.Version ) ) return null;
		return "hook:" + provider.Id + "@" + listener.Imports[provider.Id] + "/" + key;
	}
	public static void Import( SBProgram program, string reference, bool hook, string location )
	{
		var parts = reference.Split( '/' );
		var module = parts[0].Split( '@' );
		if ( parts.Length != (hook ? 2 : 1) || module.Length != 2 || !SBParser.IsId( module[0] ) || module[0] == program.Id
			|| !Pin( module[1] ) || hook && (!SuperuserKey.IsValid( parts[1] ) || parts[1].Length > 48) )
			throw new Exception( location + "Expected another module as id@1.0.0 or id@1.0.0+" + (hook ? ", then /name." : ".") );
		var id = module[0];
		if ( program.Imports.ContainsKey( id ) && program.Imports[id] != module[1] ) throw new Exception( location + "Conflicting versions for " + id + "." );
		program.Imports[id] = module[1];
		if ( hook && !program.Hooks.Contains( reference ) ) program.Hooks.Add( reference );
		if ( program.Hooks.Count > 32 ) throw new Exception( location + "Use at most 32 hook imports." );
		var ids = program.Requires == "" ? new List<string>() : program.Requires.Split( ',' ).ToList();
		if ( !ids.Contains( id ) ) ids.Add( id );
		if ( ids.Count > 32 ) throw new Exception( location + "Use at most 32 required modules." );
		program.Requires = string.Join( ",", ids );
		var capability = "module:" + parts[0];
		if ( !program.Capabilities.Contains( capability ) ) program.Capabilities.Add( capability );
	}

	public static void ImportLabel( SBProgram program, string reference, string location )
	{
		Import( program, reference, true, location );
		if ( !program.LabelImports.Contains( reference ) ) program.LabelImports.Add( reference );
	}

	public static string Problem( SBProgram program, string id, SBProgram provider )
	{
		var required = id + "@" + program.Imports[id];
		if ( provider is null || provider.Id != id || !Satisfies( program.Imports[id], provider.Version ) )
			return "Requires " + required + (provider is null ? ". Install it first." : ", not " + provider.Version + ". Choose a compatible release.");
		if ( program.Needs.ContainsKey( id ) )
			foreach ( var promise in program.Needs[id] )
				if ( !provider.Promises.Contains( promise ) ) return required + " does not provide " + promise + ".";
		foreach ( var slot in program.SlotImports )
			if ( slot.StartsWith( required + "/" ) && !provider.Slots.Contains( slot.Substring( required.Length + 1 ) ) ) return "Missing UI slot: " + slot + ".";
		foreach ( var label in program.LabelImports )
			if ( label.StartsWith( required + "/" ) && !provider.Labels.Contains( label.Substring( required.Length + 1 ) ) ) return "Missing player label: " + label + ".";
		foreach ( var hook in program.Hooks )
			if ( hook.StartsWith( required + "/" ) && !provider.Exports.Contains( hook.Substring( required.Length + 1 ) ) ) return "Missing hook: " + hook + ".";
		return "";
	}
}
