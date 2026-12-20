/// <summary>Only this closed set of scalar facts may cross from a provider into the VM.</summary>
public sealed class SBAppearanceInfo
{
	public string ModelPath = "";
	public string ModelName = "";
	public string SourceType = "";
	public string SourceId = "";
	public string SourceName = "";
	public string Thumbnail = "";
	public float Scale = 1f;
	public float Opacity = 1f;
	public int Effects;

	public static string FieldType( string kind, string field )
	{
		if ( field == "source_id" || field == "source_type" || field == "source_name" ) return "string";
		if ( kind == "source" ) return field == "usage" ? "int" : "";
		if ( field == "effects" ) return "int";
		if ( field == "scale" || field == "opacity" ) return "number";
		return field == "model_name" || field == "model_path" || field == "thumbnail" ? "string" : "";
	}

	// A pre-publication decision must never be made on a truncated or repaired identity.
	public bool Canonical() => SourceType == SBChatText.Clean( SourceType, 32 ) && SourceId == SBChatText.Clean( SourceId, 160 )
		&& ModelPath == SBChatText.Clean( ModelPath, 1024 );

	SBValue Record( string kind )
	{
		var value = new SBValue( kind, "" );
		value.Fields = new Dictionary<string, SBValue>();
		value.Fields["source_type"] = SBDataValue.Text( SBChatText.Clean( SourceType, 32 ) );
		value.Fields["source_id"] = SBDataValue.Text( SBChatText.Clean( SourceId, 160 ) );
		value.Fields["source_name"] = SBDataValue.Text( SBChatText.Clean( SourceName, 128 ) );
		return value;
	}

	public SBValue Source( int usage )
	{
		var value = Record( "source" );
		value.Fields["usage"] = SBDataValue.Int( usage );
		return value;
	}

	// Images in script tables can be composed by the script. Permit only mounted images or
	// engine thumbnails of concrete model paths, never an arbitrary package or URL.
	public static string Image( string value )
	{
		if ( string.IsNullOrEmpty( value ) || value.Length > 256 ) return "";
		if ( !value.StartsWith( "thumb:" ) ) return SBPickerItem.Image( value );
		var mounted = value.StartsWith( "thumb:mount://" );
		var path = value.Substring( mounted ? 14 : 6 ).ToLowerInvariant();
		if ( !path.EndsWith( ".vmdl" ) || !path.Contains( "/" ) || SBSpaceValues.Asset( path ) != path ) return "";
		return value;
	}

	public SBValue Snapshot()
	{
		var value = Record( "appearance" );
		value.Fields["model_path"] = SBDataValue.Text( SBChatText.Clean( ModelPath, 1024 ) );
		value.Fields["model_name"] = SBDataValue.Text( SBChatText.Clean( ModelName, 128 ) );
		var image = Image( Thumbnail );
		if ( image == "" && !string.IsNullOrEmpty( ModelPath ) && ModelPath.Length <= 250 ) image = Image( "thumb:" + ModelPath );
		value.Fields["thumbnail"] = SBDataValue.Text( image );
		value.Fields["scale"] = SBDataValue.Number( Scale );
		value.Fields["opacity"] = SBDataValue.Number( Opacity );
		value.Fields["effects"] = SBDataValue.Int( Effects );
		return value;
	}
}
