/// <summary>Static, exact imports. The unversioned id also goes into the regular lifecycle graph.</summary>
public static class SBHooks
{
	public static void Import( SBProgram program, string reference, bool hook, string location )
	{
		var parts = reference.Split( '/' );
		var module = parts[0].Split( '@' );
		if ( parts.Length != (hook ? 2 : 1) || module.Length != 2 || !SBParser.IsId( module[0] ) || module[0] == program.Id
			|| !SBRegistryWire.Version( module[1] ) || hook && (!SuperuserKey.IsValid( parts[1] ) || parts[1].Length > 48) )
			throw new Exception( location + "Expected another module's exact id@version" + (hook ? "/hook." : ".") );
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
		if ( provider is null || provider.Id != id || provider.Version != program.Imports[id] )
			return "Requires " + required + (provider is null ? ". Not installed." : ". Installed: " + provider.Version + ".");
		foreach ( var slot in program.SlotImports )
			if ( slot.StartsWith( required + "/" ) && !provider.Slots.Contains( slot.Substring( required.Length + 1 ) ) ) return "Missing UI slot: " + slot + ".";
		foreach ( var label in program.LabelImports )
			if ( label.StartsWith( required + "/" ) && !provider.Labels.Contains( label.Substring( required.Length + 1 ) ) ) return "Missing player label: " + label + ".";
		foreach ( var hook in program.Hooks )
			if ( hook.StartsWith( required + "/" ) && !provider.Exports.Contains( hook.Substring( required.Length + 1 ) ) ) return "Missing hook: " + hook + ".";
		return "";
	}
}
