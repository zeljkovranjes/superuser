/// <summary>A reviewed revision. Only the host's explicit manifest, never a directory listing or sync record, can install code.</summary>
public sealed class SBProject
{
	public string Id;
	public string Hash;
	public string Source;
	public bool Registry;
	public bool Localizing;
	public Dictionary<string, string> Files;
	public SBProgram Program;
	public string Error = "";
	public string ReleaseBuild = "";
	public bool Follow;
	public string Origin = "";
	public string UpdateError = "";

	public static SBProject Read( JsonObject input, bool registry, string pinned )
	{
		var project = new SBProject();
		project.Registry = registry;
		project.Id = SuperuserJson.Text( input, "id", 48, "sBreen" );
		if ( !LegalId( project.Id ) ) throw new Exception( "Reserved module id." );
		var files = SuperuserJson.Object( input, "files", "sBreen" );
		if ( files.Count > SBCompiler.MaximumFiles ) throw new Exception( "A module has at most " + SBCompiler.MaximumFiles + " files." );
		project.Files = Json.Deserialize<Dictionary<string, string>>( files.ToJsonString() );
		project.Source = SBCompiler.Join( project.Files );
		project.Hash = SBRegistryHost.Hash( project.Source );
		if ( pinned != null && pinned != project.Hash ) throw new Exception( "Source does not match the selected SHA-256 revision." );
		project.Program = SBCompiler.Compile( project.Source );
		if ( project.Program.Id != project.Id ) throw new Exception( "Module id does not match its project." );
		return project;
	}

	public static bool LegalId( string id ) => SBCompiler.LegalId( id );

	public JsonObject Export( bool index )
	{
		var row = new JsonObject();
		row["id"] = JsonValue.Create( Id );
		row["version"] = JsonValue.Create( Program is null ? "" : Program.Version );
		row["hash"] = JsonValue.Create( Hash );
		row["bundled"] = JsonValue.Create( false );
		row["registry"] = JsonValue.Create( Registry );
		if ( Registry ) row["releaseBuild"] = JsonValue.Create( ReleaseBuild );
		if ( Registry && Follow ) row["follow"] = JsonValue.Create( true );
		if ( Registry && Follow ) row["origin"] = JsonValue.Create( Origin );
		if ( UpdateError != "" ) row["updateError"] = JsonValue.Create( UpdateError );
		if ( Error != "" ) row["error"] = JsonValue.Create( Error );
		if ( !index && Files is not null )
		{
			row["source"] = JsonValue.Create( Source );
			var files = new JsonObject();
			foreach ( var name in Files.Keys ) files[name] = JsonValue.Create( Files[name] );
			row["files"] = files;
		}
		return row;
	}
}
