public static class SBEmoteTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var hand = SBEmotes.Glyph( "thumbs_up" );
		var heart = SBEmotes.Glyph( "heart" );
		if ( hand != "\ud83d\udc4d" || SBEmotes.Name( hand ) != "thumbsup" || SBEmotes.Name( "+1" ) != "thumbsup"
			|| SBEmotes.Glyph( ":unknown:" ) != "" || SBEmotes.Length( "a" + hand + heart, 1 ) != hand.Length
			|| SBEmotes.Length( heart, 0 ) != 2 || SBEmotes.Length( hand, 1 ) != 0 )
			failures.Add( "Aliases and rendered glyphs must resolve without splitting Unicode." );
		if ( SBEmotes.Length( hand + "\ud83c\udffe", 0 ) != 0 || SBEmotes.Length( heart + "\u200d\ud83d\udd25", 0 ) != 0
			|| SBEmotes.Length( heart + "\u200d\ud83d\udd25", 3 ) != 0 || SBEmotes.Length( "\ud83d", 0 ) != 0 )
			failures.Add( "Unsupported compound emoji must remain intact as plain text." );
		var counts = new Dictionary<string, int>();
		counts["unknown"] = 500;
		counts["thumbsup"] = 40;
		counts["cat"] = 2;
		counts["dog"] = 8;
		var wheel = SBEmotes.Wheel( counts );
		if ( wheel.Count != 8 || wheel[0] != "thumbsup" || wheel[1] != "dog" || wheel[2] != "cat" || wheel[3] != "heart" )
			failures.Add( "The wheel must prioritize frequent reactions and fill empty slots without duplicates." );
		counts["frog"] = 9;
		counts["chicken"] = 7;
		counts["fries"] = 6;
		counts["burger"] = 5;
		counts["taco"] = 10;
		counts["rocket"] = 3;
		wheel = SBEmotes.Wheel( counts );
		if ( wheel.Count != 8 || wheel[1] != "taco" || wheel.Contains( "cat" ) || wheel[7] != "rocket" )
			failures.Add( "A newly frequent reaction must displace the least used." );
		if ( SBEmotes.Direction( 5f, -5f ) != -1 || SBEmotes.Direction( 0f, -80f ) != 0 || SBEmotes.Direction( 80f, 0f ) != 2
			|| SBEmotes.Direction( 0f, 80f ) != 4 || SBEmotes.Direction( -80f, -80f ) != 7 )
			failures.Add( "Quick reactions must follow the pointer and cancel on a centered release." );
		return failures;
	}
}
