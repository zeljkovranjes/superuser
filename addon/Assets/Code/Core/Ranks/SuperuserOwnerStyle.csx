/// <summary>
/// The owners' display name and color. Owner is a list of players, not a group, and stays out of the ranks file: an
/// older Superuser refuses ranks with a field it doesn't know. Presentation only, never an input to a permission.
/// </summary>
public sealed class SuperuserOwnerStyle
{
	/// <summary>Superuser's own module file for it (see <see cref="SuperuserModuleData"/>).</summary>
	public const string FileModule = "superuser";
	public const string FileName = "owner-style";
	public const string DefaultColor = "#e0a84a";

	public readonly string DisplayName;
	public readonly string ColorHex;

	public SuperuserOwnerStyle( string displayName, string colorHex )
	{
		if ( !SuperuserGroup.ValidDisplayName( displayName ) ) throw new Exception( $"A rank name must be at most {SuperuserGroup.MaximumDisplayNameLength} visible characters." );
		if ( !SuperuserGroup.ValidColorHex( colorHex ) ) throw new Exception( "A rank color must be #rrggbb or empty." );
		DisplayName = displayName;
		ColorHex = colorHex.ToLowerInvariant();
	}

	/// <summary>The file's JSON; null (no file) when nothing is customized.</summary>
	public string Write()
	{
		if ( DisplayName == "" && ColorHex == "" ) return null;
		var json = new JsonObject();
		SuperuserRanksFormat.WriteAppearance( json, DisplayName, ColorHex );
		return json.ToJsonString();
	}

	/// <summary>Reads the file (null for none). Throws naming what is wrong; fields a later version added are ignored.</summary>
	public static SuperuserOwnerStyle Read( string text )
	{
		if ( text is null ) return new SuperuserOwnerStyle( "", "" );
		var json = SuperuserJson.Parse( text );
		return new SuperuserOwnerStyle( SuperuserRanksFormat.ReadDisplayName( json, FileName ), SuperuserRanksFormat.ReadColorHex( json, FileName ) );
	}
}
