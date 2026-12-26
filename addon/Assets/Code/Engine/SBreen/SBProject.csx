/// <summary>A reviewed revision. Only the host's explicit manifest, never a directory listing or sync record, can install code.</summary>
public sealed class SBProject
{
	public string Id;
	public string Hash;
	public string Source;
	public bool Registry;
	public bool Localizing;
	/// <summary>The owner approved this reviewed release over a local project with the same ID.</summary>
	public bool Replacing;
	public Dictionary<string, string> Files;
	public SBProgram Program;
	public string Error = "";
	public string ReleaseBuild = "";
	public bool Follow;
	public string Origin = "";
	public string UpdateError = "";
	public bool ResolveUnavailable;
	public string FailedVersion = "";
	public string FailedHash = "";
	public bool Legacy;
	bool _unknownLegacy;
	public string Recorded = "";
	public bool Security;
	public string Removal = "";

	public void Pin( string release, string hash, string floor, bool legacy )
	{
		SBUpdates.Pin( Program, Id, release, hash, Hash, floor, SuperuserMenuParts.SuperuserVersion, Registry && legacy );
		Legacy = Registry && legacy;
		ReleaseBuild = floor;
		Recorded = release;
	}

	// Retain the original index metadata even when the file cannot be read. A later
	// unrelated save must not convert an unknown or known legacy release to a new pin.
	public static SBProject Installed( JsonObject row, string text )
	{
		var reg = row["registry"].GetValue<bool>();
		var fallback = new SBProject { Registry = reg, Hash = row["hash"].ToString(), Id = row["id"].ToString() };
		try
		{
			fallback._unknownLegacy = reg && row["legacy"] is null;
			fallback.Legacy = reg && !fallback._unknownLegacy && row["legacy"].GetValue<bool>();
			fallback.Recorded = SuperuserJson.Text( row, "version", 20, "sBreen" );
			if ( reg ) fallback.ReleaseBuild = row["releaseBuild"]?.ToString() ?? "";
			if ( text is null || text.Length > 640000 ) throw new Exception( "Invalid or missing project." );
			var input = SuperuserJson.Parse( text );
			var project = Read( input, reg, fallback.Hash );
			SBUpdates.Restore( row, input, project.Program, project.Hash );
			fallback.Recorded = row["version"].ToString();
			fallback.ReleaseBuild = reg ? row["releaseBuild"].ToString() : project.Program.MinSuperuser;
			fallback.Legacy = reg && row["legacy"].GetValue<bool>();
			fallback._unknownLegacy = false;
			project.Pin( fallback.Recorded, fallback.Hash, fallback.ReleaseBuild, fallback.Legacy );
			return project;
		}
		catch ( Exception e )
		{
			fallback.Error = e.Message + (reg ? " Choose a compatible release under Registry > Versions. Saved data is retained." : " Check the project in Studio." );
			return fallback;
		}
	}

	public SBProject Consent( bool follow, string origin )
	{
		return new SBProject { Id = Id, Files = Files, Hash = Hash, Registry = Registry, ReleaseBuild = ReleaseBuild,
			Legacy = Legacy, _unknownLegacy = _unknownLegacy, Program = Program, Source = Source, Recorded = Recorded, Error = Error, Follow = follow, Origin = origin,
			Security = Security, Removal = Removal };
	}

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
		row["version"] = JsonValue.Create( Program is null ? Recorded : Program.Version );
		if ( Registry && !_unknownLegacy ) row["legacy"] = JsonValue.Create( Legacy );
		if ( FailedVersion != "" )
		{
			row["failedVersion"] = JsonValue.Create( FailedVersion );
			row["failedHash"] = JsonValue.Create( FailedHash );
		}
		row["hash"] = JsonValue.Create( Hash );
		row["bundled"] = JsonValue.Create( false );
		row["registry"] = JsonValue.Create( Registry );
		if ( Registry ) row["releaseBuild"] = JsonValue.Create( ReleaseBuild );
		if ( Registry && Follow ) row["follow"] = JsonValue.Create( true );
		if ( Registry && Follow ) row["origin"] = JsonValue.Create( Origin );
		if ( UpdateError != "" ) row["updateError"] = JsonValue.Create( UpdateError );
		if ( Error != "" ) row["error"] = JsonValue.Create( Error );
		if ( Security )
		{
			row["security"] = JsonValue.Create( true );
			row["reason"] = JsonValue.Create( Removal );
		}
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
