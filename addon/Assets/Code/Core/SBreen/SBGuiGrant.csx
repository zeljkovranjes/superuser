/// <summary>A lease belongs to a connection and one immutable program/permission revision.</summary>
public sealed class SBGuiGrant
{
	public const int Input = 256;
	public const int Images = 512;
	public const int Keys = 1024;
	public const int Chat = 2048;
	public const int SurfaceBits = 255;
	public Guid Connection;
	public Func<string, int> LiveMask;
	public Guid Version;
	public int Mask;
	public int Seen;
	SBWindowLimit _limit = new SBWindowLimit( 8, 5 );

	// Filtering removes declarations. Client ordinals are densely reassigned; server checks always use the original mask.
	public static int ProjectedMask( int mask )
	{
		var projected = mask & ~SurfaceBits;
		var bit = 1;
		for ( var i = 1; i <= SurfaceBits; i *= 2 )
		{
			if ( (mask & i) == 0 ) continue;
			projected |= bit;
			bit *= 2;
		}
		return projected;
	}

	public bool Change( int mask )
	{
		if ( Mask == mask ) return false;
		Mask = mask;
		Version = Guid.NewGuid();
		return true;
	}

	public static string SingleLine( string value ) => SBChatText.Clean( value.Replace( "\r\n", " " ).Replace( '\n', ' ' ).Replace( '\r', ' ' ), 1024 );

	public static bool Payload( string key, string value )
	{
		if ( string.IsNullOrEmpty( key ) || key.Length > 48 || !SBParser.IsId( key ) || value is null || value.Length > 1024 ) return false;
		for ( int i = 0; i < value.Length; i++ )
		{
			var c = value[i];
			if ( char.IsControl( c ) || char.IsLowSurrogate( c ) ) return false;
			if ( char.IsHighSurrogate( c ) && (++i == value.Length || !char.IsLowSurrogate( value[i] )) ) return false;
		}
		return true;
	}

	public bool Accept( SBGuiDefinition definition, Guid sender, Guid version, string actor, string surface, string kind, string topic, string value, double now )
	{
		if ( Connection != sender || Version != version || version == Guid.Empty || (Mask & Input) == 0 ) return false;
		if ( string.IsNullOrEmpty( surface ) || surface.Length > 48 || !definition.Surfaces.ContainsKey( surface ) || (Mask & definition.Surfaces[surface].Bit) == 0 ) return false;
		if ( kind != "send" && kind != "run" || !Payload( topic, value ) ) return false;
		return _limit.Allow( now ) && Mask == LiveMask( actor );
	}

	public static List<SBValue> Message( string player, string topic, string value )
	{
		if ( !SuperuserSteamId.IsValid( player ) || !Payload( topic, value ) ) throw new Exception( "Invalid GUI message." );
		return new List<SBValue> { new SBValue( "player", player ), SBDataValue.Text( topic ), SBDataValue.Text( value ) };
	}
}
