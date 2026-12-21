public static class SBReaderStyleTests
{
	static void Reject( List<string> errors, string data, string message )
	{
		try { SBReaderStyle.Read( data ); }
		catch ( Exception ) { return; }
		errors.Add( message );
	}

	public static List<string> Run()
	{
		var errors = new List<string>();
		var page = new SBPageBundle();
		page.Start( "Guide", 3, "guide.example.org" );
		page.Add( null, "Hello", "markdown" );
		var legacy = SBPageBundle.Decode( page.Encode() );
		if ( legacy.Style is not null || legacy.DismissKey != "" || legacy.Automatic || legacy.Contents[0] != "Hello" ) errors.Add( "Legacy page gained preferences or changed content." );

		var style = SBReaderStyle.Read( "" );
		style.Accent = "#Ff9911"; style.MatchTheme = false; style.Navigation = "tabs";
		style.Width = 1320; style.Height = 360; style.TitleSize = 46; style.Padding = 8;
		style.Banner = "A \"quoted\" headline"; style.BannerImage = "/ui/cards/photo-1.webp";
		style.Gradient = "#abcdef"; style.ShowDividers = false; style.CopyText = "play.example.org";
		style.Accept = "Continue & play";
		var json = style.Encode();
		page.Style = style;
		page.Automatic = true;
		page.DismissKey = "guide/host/7";
		for ( var i = 2; i < 5; i++ ) { page.Tab( "Local " + i ); page.Add( null, "# Page " + i, "markdown" ); }
		page.Tab( "Last" ); page.Add( "https://guide.example.org/five", "<p>Offline</p>", "html" );
		var packet = page.Encode();
		var read = SBPageBundle.Decode( packet );
		if ( read.Style is null || read.Style.Encode() != json || !read.Automatic || read.DismissKey != page.DismissKey || read.Delay != 3
			|| read.Urls[4] != "https://guide.example.org/five" || read.Contents[4] != "<p>Offline</p>" ) errors.Add( "Styled delivery lost the fifth fallback, preferences or styling." );
		page.Automatic = false;
		var manual = SBPageBundle.Decode( page.Encode() );
		if ( manual.Automatic || manual.DismissKey != page.DismissKey ) errors.Add( "Manual pages must keep the opt-out control without triggering auto-skip." );
		try { page.Tab( "Sixth" ); errors.Add( "A sixth page was admitted." ); }
		catch ( Exception ) { }

		var bad = SuperuserJson.Parse( json );
		foreach ( var image in new List<string> { "https://example.org/p.jpg", "//evil.com/p.png", "ui/../p.png", "ui/%2e/p.png", "ui/foo.svg", "file:p.png", "ui\\banner.png" } )
		{
			bad["image"] = JsonValue.Create( image );
			Reject( errors, bad.ToJsonString(), "Unsafe image: " + image );
		}
		bad = SuperuserJson.Parse( json );
		bad["accent"] = JsonValue.Create( "#01020300" );
		Reject( errors, bad.ToJsonString(), "Alpha-bearing color was admitted." );
		var altered = SuperuserJson.Parse( packet );
		altered["style"] = JsonValue.Create( bad.ToJsonString() );
		read = SBPageBundle.Decode( altered.ToJsonString() );
		if ( read.Style is not null || read.Contents[4] != "<p>Offline</p>" ) errors.Add( "Unsafe styling was applied or cost a fallback." );
		bad = SuperuserJson.Parse( json );
		bad["width"] = JsonValue.Create( 4294968176L );
		Reject( errors, bad.ToJsonString(), "Reader width wrapped around." );
		bad["width"] = JsonValue.Create( 419 );
		Reject( errors, bad.ToJsonString(), "Narrow theme hid player controls." );
		bad["width"] = JsonValue.Create( 420 );
		bad["accept"] = JsonValue.Create( "\u202ehidden" );
		Reject( errors, bad.ToJsonString(), "Directional override reached an action label." );
		Reject( errors, json + new string( ' ', 1800 ), "Style length not bounded before parsing." );
		style.CopyText = new string( '界', 256 );
		try { style.Encode(); errors.Add( "Encoded document can exceed the setting's wire budget." ); }
		catch ( Exception ) { }
		return errors;
	}
}
