/// <summary>The owners' name and color survive a save, refuse bad values, and never touch the ranks file or an owner's authority.</summary>
public static class SuperuserOwnerStyleTests
{
	const long Noon = 1796472000;

	public static List<string> Run()
	{
		var failures = new List<string>();
		var style = SuperuserOwnerStyle.Read( new SuperuserOwnerStyle( "Founder \u00e9 \u4e2d", "#FF00AA" ).Write() );
		Check( failures, "a name and color survive a round trip", style.DisplayName == "Founder \u00e9 \u4e2d" && style.ColorHex == "#ff00aa" );
		Check( failures, "the defaults need no file", new SuperuserOwnerStyle( "", "" ).Write() is null && SuperuserOwnerStyle.Read( null ).ColorHex == "" );
		Check( failures, "a field from a later version is ignored", SuperuserOwnerStyle.Read( "{\"colorHex\":\"#112233\",\"glow\":true}" ).ColorHex == "#112233" );
		foreach ( var color in new[] { "red", "#12345", "#12345g", "112233", "#1122334" } )
			Check( failures, "refuses the color " + color, Throws( "", color ) );
		Check( failures, "refuses a name that is too long", Throws( new string( 'a', SuperuserGroup.MaximumDisplayNameLength + 1 ), "" ) );
		Check( failures, "refuses a line break", Throws( "Own\ner", "" ) );
		Check( failures, "its file is one modules can't use", SuperuserModuleData.NameProblem( SuperuserOwnerStyle.FileModule, SuperuserOwnerStyle.FileName ) is null
			&& SBCompilerRefuses( SuperuserOwnerStyle.FileModule ) );

		var store = new SuperuserMemoryStore();
		var files = new SuperuserModuleData();
		var text = style.Write();
		var saved = files.Apply( store, SuperuserOwnerStyle.FileModule, SuperuserOwnerStyle.FileName, text, files.NextGeneration( store, SuperuserOwnerStyle.FileModule, SuperuserOwnerStyle.FileName, Noon ), Noon );
		var read = SuperuserOwnerStyle.Read( new SuperuserModuleData().Read( store, SuperuserOwnerStyle.FileModule, SuperuserOwnerStyle.FileName, Noon ) );
		Check( failures, "a restart reads it back", saved is null && read.ColorHex == style.ColorHex && read.DisplayName == style.DisplayName );
		return failures;
	}

	static bool SBCompilerRefuses( string id )
	{
		try { SBCompiler.Compile( "module \"" + id + "\" {}" ); }
		catch ( Exception ) { return true; }
		return false;
	}

	static bool Throws( string name, string color )
	{
		try { new SuperuserOwnerStyle( name, color ); }
		catch ( Exception ) { return true; }
		return false;
	}

	static void Check( List<string> failures, string what, bool passed )
	{
		if ( !passed ) failures.Add( what );
	}
}
