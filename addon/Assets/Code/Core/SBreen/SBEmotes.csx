/// <summary>The same plain Unicode characters for completion, chat lines and quick reactions.</summary>
public static class SBEmotes
{
	public const int Slots = 8;
	static readonly Dictionary<string, string> ByName = new Dictionary<string, string>();
	static readonly Dictionary<string, string> ByGlyph = new Dictionary<string, string>();
	static readonly Dictionary<string, string> Sections = new Dictionary<string, string>();
	static readonly string[] Defaults = "thumbsup heart joy fire wave clap thinking eyes".Split( ' ' );

	static void Section( string title, string entries )
	{
		foreach ( var entry in entries.Split( ' ' ) )
		{
			var pair = entry.Split( '=' );
			ByName[pair[0]] = pair[1];
			ByGlyph[pair[1]] = pair[0];
			Sections[pair[0]] = title;
		}
	}

	public static Dictionary<string, string> All()
	{
		if ( ByName.Count > 0 ) return ByName;
		Section( "Faces", "smile=\ud83d\ude04 grin=\ud83d\ude01 joy=\ud83d\ude02 rofl=\ud83e\udd23 wink=\ud83d\ude09 blush=\ud83d\ude0a heart_eyes=\ud83d\ude0d kissing_heart=\ud83d\ude18 "
			+ "sunglasses=\ud83d\ude0e thinking=\ud83e\udd14 neutral_face=\ud83d\ude10 unamused=\ud83d\ude12 rolling_eyes=\ud83d\ude44 smirk=\ud83d\ude0f upside_down=\ud83d\ude43 sweat_smile=\ud83d\ude05 "
			+ "sleeping=\ud83d\ude34 cry=\ud83d\ude22 sob=\ud83d\ude2d pleading=\ud83e\udd7a scream=\ud83d\ude31 rage=\ud83d\ude21 exploding_head=\ud83e\udd2f clown=\ud83e\udd21" );
		Section( "Gestures", "wave=\ud83d\udc4b thumbsup=\ud83d\udc4d thumbsdown=\ud83d\udc4e clap=\ud83d\udc4f raised_hands=\ud83d\ude4c pray=\ud83d\ude4f ok_hand=\ud83d\udc4c muscle=\ud83d\udcaa "
			+ "fist=\u270a handshake=\ud83e\udd1d point_right=\ud83d\udc49 point_left=\ud83d\udc48 point_up=\ud83d\udc46 point_down=\ud83d\udc47 eyes=\ud83d\udc40 brain=\ud83e\udde0" );
		Section( "Reactions", "heart=\u2764\ufe0f broken_heart=\ud83d\udc94 blue_heart=\ud83d\udc99 purple_heart=\ud83d\udc9c fire=\ud83d\udd25 star=\u2b50 sparkles=\u2728 boom=\ud83d\udca5 "
			+ "100=\ud83d\udcaf check=\u2705 x=\u274c question=\u2753 exclamation=\u2757 skull=\ud83d\udc80 ghost=\ud83d\udc7b alien=\ud83d\udc7d" );
		Section( "Animals and nature", "dog=\ud83d\udc36 cat=\ud83d\udc31 frog=\ud83d\udc38 fox=\ud83e\udd8a bear=\ud83d\udc3b panda=\ud83d\udc3c monkey=\ud83d\udc35 chicken=\ud83d\udc14 "
			+ "penguin=\ud83d\udc27 whale=\ud83d\udc33 bee=\ud83d\udc1d turtle=\ud83d\udc22 rose=\ud83c\udf39 rainbow=\ud83c\udf08 moon=\ud83c\udf19 zap=\u26a1" );
		Section( "Food and games", "pizza=\ud83c\udf55 burger=\ud83c\udf54 fries=\ud83c\udf5f taco=\ud83c\udf2e cake=\ud83c\udf82 cookie=\ud83c\udf6a popcorn=\ud83c\udf7f coffee=\u2615 "
			+ "video_game=\ud83c\udfae dice=\ud83c\udfb2 dart=\ud83c\udfaf trophy=\ud83c\udfc6 crown=\ud83d\udc51 tada=\ud83c\udf89 rocket=\ud83d\ude80 bomb=\ud83d\udca3" );
		ByName["+1"] = ByName["thumbsup"];
		ByName["-1"] = ByName["thumbsdown"];
		ByName["thumbs_up"] = ByName["thumbsup"];
		ByName["thumbs_down"] = ByName["thumbsdown"];
		ByName["laughing"] = ByName["joy"];
		return ByName;
	}

	public static string Glyph( string name )
	{
		if ( string.IsNullOrEmpty( name ) ) return "";
		var key = name.ToLowerInvariant();
		return All().ContainsKey( key ) ? ByName[key] : "";
	}

	public static string Name( string code )
	{
		if ( string.IsNullOrEmpty( code ) ) return "";
		All();
		if ( ByGlyph.ContainsKey( code ) ) return ByGlyph[code];
		var glyph = Glyph( code );
		return glyph == "" ? "" : ByGlyph[glyph];
	}

	public static string Category( string name ) => Sections.ContainsKey( name ) ? Sections[name] : "";

	// Leave compound or skin-tone sequences intact in the plain text run. Never match half a surrogate pair.
	public static int Length( string text, int start )
	{
		if ( start < 0 || start >= text.Length ) return 0;
		var first = text[start];
		if ( first < 0x2600 || first > 0x2bff && (first < 0xd83c || first > 0xd83e) ) return 0;
		if ( start > 0 && text[start - 1] == 0x200d ) return 0;
		var end = start + (first >= 0xd83c ? 2 : 1);
		if ( end > text.Length ) return 0;
		if ( end < text.Length && text[end] == 0xfe0f ) end++;
		if ( end < text.Length && (text[end] == 0x200d || text[end] == 0xfe0e) ) return 0;
		if ( end + 1 < text.Length && text[end] == 0xd83c && text[end + 1] >= 0xdffb && text[end + 1] <= 0xdfff ) return 0;
		All();
		return ByGlyph.ContainsKey( text.Substring( start, end - start ) ) ? end - start : 0;
	}

	public static List<string> Wheel( Dictionary<string, int> counts )
	{
		var slots = new List<string>( Slots );
		foreach ( var key in counts.Keys )
		{
			if ( counts[key] <= 0 || Name( key ) != key ) continue;
			var at = 0;
			while ( at < slots.Count && counts[slots[at]] >= counts[key] ) at++;
			if ( at == Slots ) continue;
			if ( slots.Count == Slots ) slots.RemoveAt( Slots - 1 );
			slots.Insert( at, key );
		}
		foreach ( var key in Defaults )
		{
			if ( slots.Count == Slots ) break;
			if ( !slots.Contains( key ) ) slots.Add( key );
		}
		return slots;
	}

	/// <summary>Clockwise from twelve o'clock. Releasing in the center cancels the gesture.</summary>
	public static int Direction( float x, float y )
	{
		if ( x * x + y * y < 28f * 28f ) return -1;
		var turn = MathF.Atan2( x, -y ) / (2f * MathF.PI);
		return (int)((1f + turn) * Slots + 0.5f) % Slots;
	}
}
