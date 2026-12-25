/// <summary>One visible mesh of a body: "path|groups|skin|tint". Everything after the path is optional, so a plain list of paths still reads.</summary>
public sealed class SBOutfitPart
{
	public const int Maximum = 20;
	public string Path = "";
	public string Groups = "";
	public string Skin = "";
	public string Tint = "";

	public static string Write( string path, string groups, string skin, string tint )
	{
		var text = path + "|" + groups + "|" + (SBPoseState.IsName( skin ) && skin != "default" ? skin : "") + "|" + (tint == "#ffffff" ? "" : tint);
		return text.TrimEnd( '|' );
	}

	public static List<SBOutfitPart> Read( string text )
	{
		var parts = new List<SBOutfitPart>();
		if ( string.IsNullOrEmpty( text ) ) return parts;
		foreach ( var item in text.Split( ';' ) )
		{
			if ( parts.Count >= Maximum ) break;
			var fields = item.Split( '|' );
			if ( fields[0] == "" ) continue;
			var part = new SBOutfitPart { Path = fields[0] };
			if ( fields.Length > 1 && ulong.TryParse( fields[1], out var groups ) ) part.Groups = fields[1];
			if ( fields.Length > 2 && SBPoseState.IsName( fields[2] ) ) part.Skin = fields[2];
			if ( fields.Length > 3 && SuperuserPrefixColor.ParseHex( fields[3] ) >= 0 ) part.Tint = fields[3];
			parts.Add( part );
		}
		return parts;
	}
}
