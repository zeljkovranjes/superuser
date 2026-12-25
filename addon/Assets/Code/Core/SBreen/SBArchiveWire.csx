/// <summary>Only the preview projection and one snapshot travel. Both JSON fragments are ASCII, so a chunk boundary cannot split a scalar.</summary>
public sealed class SBArchiveWire
{
	const int HeaderLimit = SBCompiler.MaximumBytes * 6 + 8192;
	public const int Maximum = HeaderLimit + 1 + SBArchiveSnapshot.Maximum;
	public string Permission;
	public SBProgram Program;
	public SBArchiveSnapshot Snapshot;

	public static string Encode( string module, string permission, string source, SBArchiveEntry entry, string payload, double offset = 0, string cue = "", string place = "" )
	{
		if ( string.IsNullOrEmpty( source ) || source.Length > SBCompiler.MaximumBytes || string.IsNullOrEmpty( payload ) || payload.Length != entry.Bytes ) return null;
		if ( cue != "" )
		{
			var position = SBArchiveSnapshot.CueOffset( entry, payload, cue );
			if ( position < 0 ) return null;
			offset += position;
		}
		var header = new JsonObject();
		header["module"] = JsonValue.Create( module );
		header["permission"] = JsonValue.Create( permission );
		header["source"] = JsonValue.Create( source );
		header["entry"] = entry.Write( false );
		if ( place != "" ) header["place"] = JsonValue.Create( place );
		if ( offset > 0 ) header["offset"] = JsonValue.Create( Math.Min( offset, entry.End - entry.Start ) );
		return header.ToJsonString() + "\n" + payload;
	}

	public static SBArchiveWire Decode( string text )
	{
		var split = text.IndexOf( '\n' );
		if ( split <= 0 || split > HeaderLimit || text.Length > Maximum ) throw new Exception( "Invalid archive envelope." );
		var header = SuperuserJson.Parse( text.Substring( 0, split ) );
		var seek = header.ContainsKey( "offset" );
		var placed = header.ContainsKey( "place" );
		SuperuserJson.Fields( header, "module,permission,source,entry" + (placed ? ",place" : "") + (seek ? ",offset" : ""), "Archive envelope" );
		var module = SuperuserJson.Text( header, "module", 48, "Archive envelope" );
		var permission = SuperuserJson.Text( header, "permission", SuperuserKey.MaximumLength, "Archive envelope" );
		var program = SBCompiler.Compile( SuperuserJson.Text( header, "source", SBCompiler.MaximumBytes, "Archive envelope" ) );
		if ( program.Id != module || !SuperuserKey.IsValid( permission ) || !permission.StartsWith( module + "." ) || program.Events.Count == 0 || program.Commands.Count != 0 ) throw new Exception( "Invalid private preview." );
		foreach ( var handler in program.Events ) if ( !handler.Name.StartsWith( "preview." ) ) throw new Exception( "Non-preview event received." );
		var entry = SBArchiveEntry.Read( SuperuserJson.Object( header, "entry", "Archive envelope" ) );
		var offset = seek ? header["offset"].GetValue<double>() : 0;
		if ( !double.IsFinite( offset ) || offset < 0 || offset > entry.End - entry.Start ) throw new Exception( "Invalid archive offset." );
		var snapshot = SBArchiveSnapshot.Decode( entry, text.Substring( split + 1 ) );
		snapshot.Cursor = offset;
		if ( placed ) snapshot.Place = SuperuserJson.Text( header, "place", 64, "Archive envelope" );
		return new SBArchiveWire { Program = program, Permission = permission, Snapshot = snapshot };
	}
}
