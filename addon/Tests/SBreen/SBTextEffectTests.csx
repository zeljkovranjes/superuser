public static class SBTextEffectTests
{
	static string Colors( SBTextLine line, double elapsed )
	{
		line.Sample( elapsed );
		var output = "";
		foreach ( var glyph in line.Glyphs ) output += SuperuserPrefixColor.ToHex( glyph.Ink );
		return output;
	}

	static string Text( SBTextLine line, double elapsed )
	{
		line.Sample( elapsed );
		var output = "";
		foreach ( var glyph in line.Glyphs ) output += glyph.Text;
		return output;
	}

	static void Classic( List<string> failures )
	{
		var custom = "[rank]Navigator[/] [bold]%name%[/]";
		if ( SBPublicLabel.Title( custom, "" ) != "Navigator" || SBPublicLabel.Title( custom, "Crew" ) != "Crew" || SBPublicLabel.Title( "", "Crew" ) != "" ) failures.Add( "Style tags leaked into the caption, a custom style lost its title, or an absent tag appeared." );
		if ( SBPublicLabel.Title( new string( 'W', 53 ), "" ) != new string( 'W', 48 ) ) failures.Add( "Incorrect public caption limit." );
		var dual = new SBTextLine( "[rank]A[/]B", "#124678", "#ffefef", true );
		if ( Colors( dual, 0 ) != "#124678#FFEFEF" ) failures.Add( "A rank span changed its plain neighbor or used the base color." );
		var prefix = new string( 'X', 64 );
		var name = new string( '[', 64 );
		var source = SBPublicLabel.Styled( "[rank]" + prefix + "[/]", name, true );
		if ( Text( new SBTextLine( source, "", "", true ), 0 ) != prefix + " " + name || Text( new SBTextLine( source, "" ), 0 ) != prefix ) failures.Add( "A combined label lost the name or expanded ordinary text limits." );
		var version = Guid.NewGuid();
		var ticket = Guid.NewGuid().ToString();
		var row = new SBPublicRow();
		var receiver = new SBPublicCache( version );
		var sender = new SBPublicView { Limit = 704 };
		var value = new string( 'y', SBPublicLabel.MaxStyled );
		row.Values["styledLabel"] = value;
		sender.Prune( new HashSet<string> { ticket } );
		sender.Project( ticket, row );
		if ( !receiver.Receive( version, sender.Packet() ) || receiver.Cell( ticket, "styledLabel" )?.Text != value ) failures.Add( "A full escaped label cannot traverse a public packet." );
		var wipe = new SBTextLine( "[cycl]DOG[/]", "" );
		if ( Colors( wipe, 99 ) != "#00FFFF#00FFFF#00FFFF" || Colors( wipe, 100 ) != "#FF3333#00FFFF#00FFFF"
			|| Colors( wipe, 299 ) != "#FF3333#FF3333#00FFFF" || Colors( wipe, 300 ) != "#FF3333#FF3333#FF3333"
			|| Colors( wipe, 400 ) != "#00FF00#FF3333#FF3333" || Colors( wipe, 1500 ) != "#00FFFF#00FFFF#00FFFF" ) failures.Add( "Sticky wipe lost a boundary, previous color or wrap." );
		var rain = new SBTextLine( "[rain]ABCDE", "" );
		if ( Colors( rain, 0 ) != "#FF3333#00FF00#FFFF00#0000FF#00FFFF" || rain.Sample( 99 )
			|| Colors( rain, 100 ) != "#00FF00#FFFF00#0000FF#00FFFF#FF3333" || Colors( rain, 500 ) != "#FF3333#00FF00#FFFF00#0000FF#00FFFF" ) failures.Add( "Rain must step every 100 ms without interpolating." );
		var scanner = new SBTextLine( "[cyln]ABCD[/]", "#654321" );
		var alias = new SBTextLine( "[KRDR speed=2]ABCD", "" );
		if ( Colors( scanner, 0 ) != "#FFFFFF#FFFFFF#FFFFFF#FFFFFF" || Colors( scanner, 1 ) != "#FFFFFF#FFFFFF#FFFFFF#FF3333"
			|| Colors( scanner, 400 ) != "#FFFFFF#FF3333#FFFFFF#FFFFFF" || Colors( alias, 200 ) != Colors( scanner, 400 )
			|| Colors( scanner, 785 ) != "#FF3333#FFFFFF#FFFFFF#FFFFFF" ) failures.Add( "Scanner or alias changed the cosine sweep or clamped its offscreen endpoint." );
		var move = new SBTextLine( "[move]ABC[/]D", "" );
		if ( move.Glyphs[0].Offset != 37 || move.Glyphs[3].Offset != 0 ) failures.Add( "Slide escaped its 40-character field." );
		move.Sample( 100 );
		if ( move.Glyphs[2].Offset != 22 ) failures.Add( "Slide must truncate its sinusoidal offset." );
		move.Sample( 393 );
		if ( move.Glyphs[0].Offset != 0 ) failures.Add( "Slide missed the left edge." );
		var marks = new SBTextLine( "[....][****]Name", "" );
		var named = new SBTextLine( "[dots][stars]Name", "" );
		if ( Text( marks, 74 ) != "o...+---Name" || Text( marks, 75 ) != ".o..-+--Name" || Text( marks, 225 ) != "...o---+Name"
			|| Text( marks, 300 ) != "...o---+Name" || Text( named, 375 ) != "..o.--+-Name" || Text( marks, 525 ) != Text( named, 600 ) ) failures.Add( "The bouncing inserts must pause at both ends and never consume adjacent text." );
		var palette = new SBTextLine( "[RED]A[/][GRN]B[/][YELW]C[/][BLUE]D[/][CYAN]E[/]^6F^7G^8H^9I", "" );
		if ( palette.Animated || Colors( palette, 0 ) != "#FF3333#00FF00#FFFF00#0000FF#00FFFF#FF5CFF#FFFFFF#000000#FF3333" ) failures.Add( "Named tags or digit palette lost classic values." );
	}

	static void Gradients( List<string> failures )
	{
		var line = new SBTextLine( "[gradient:#123:rank:#789 dir=right]ABC[/][gradient:#123:rank:#789 dir=left]DEF[/]", "#445566" );
		if ( line.Animated || Colors( line, 0 ) != "#112233#445566#778899#778899#445566#112233" ) failures.Add( "Static multi-stop gradient failed to respect the stop order or a rank stop." );
		var bottom = SBTextSpan.Parse( "gradient:#f00:#0f0:#00f dir=bottom", 0 );
		var top = SBTextSpan.Parse( "gradient:#f00:#0f0:#00f dir=top", 0 );
		if ( SuperuserPrefixColor.ToHex( bottom.Ramp.Sample( 0, 0 ) ) != "#FF0000" || SuperuserPrefixColor.ToHex( bottom.Ramp.Sample( 0.5, 0 ) ) != "#00FF00"
			|| SuperuserPrefixColor.ToHex( top.Ramp.Sample( 0, 0 ) ) != "#0000FF" || top.Ramp.Sample( 1, 0 ) != bottom.Ramp.Sample( 0, 0 ) ) failures.Add( "Top and bottom should reverse within a glyph, not along the line." );
		var vertical = new SBTextLine( "[gradient:#f00:#0f0:#00f dir=top speed=1.5]A[/][gradient:#f00:#0f0:#00f dir=bottom]A[/]", "" );
		var first = vertical.Glyphs[0].Gradient;
		var second = vertical.Glyphs[1].Gradient;
		vertical.Sample( 500 );
		if ( first is null || second is null || first == second || vertical.Glyphs[0].Gradient == first || vertical.Glyphs[1].Gradient != second ) failures.Add( "Single-letter gradient lost direction, motion or independent timing." );
		var scrolling = new SBTextLine( "[gradient:#f00:#0f0:#00f speed=1.5]ABC[/]", "" );
		if ( Colors( scrolling, 500 ) != "#00FF00#FF0000#00FF00" || Colors( scrolling, 1000 ) != "#0000FF#00FF00#FF0000" ) failures.Add( "Scrolling ramp dropped its middle stop or moved in the wrong direction." );
	}

	static void Syntax( List<string> failures )
	{
		var source = "[{rank_color}][glow]M[/][solid:#abc]O[/]D[/][color=rank]![/]";
		var role = new SBTextLine( source, "#102030" );
		var changed = new SBTextLine( source, "#817263" );
		if ( Colors( role, 0 ) != "#102030#AABBCC#102030#102030" || Colors( changed, 0 ) != "#817263#AABBCC#817263#817263"
			|| role.Glyphs[0].Shadow is null || role.Glyphs[1].Shadow is not null || role.Sample( 200 ) ) failures.Add( "Inherited or explicit colors and shadows were not scoped independently." );
		var letters = new SBTextLine( "[#ff0055]V[/][wave:amp=2]I[/][rainbow]P[/]", "#123456" );
		letters.Sample( 250 );
		if ( SuperuserPrefixColor.ToHex( letters.Glyphs[0].Ink ) != "#FF0055" || letters.Glyphs[0].Y != 0 || letters.Glyphs[1].Y < 1.9
			|| letters.Glyphs[2].Y != 0 || letters.Glyphs[2].Ink == letters.Glyphs[1].Ink ) failures.Add( "Adjacent letters were not independently styled." );
		var literal = new SBTextLine( SBTextEffects.Escape( "[rain]^1Red" ), "#123456" );
		if ( literal.Animated || Text( literal, 0 ) != "[rain]^1Red" || literal.Glyphs[0].SourceLength != 2 ) failures.Add( "Escaping a display name activated markup or lost its source range." );
		var broken = new SBTextLine( "[Red]A[/red][fake]B[unfinished", "" );
		if ( Text( broken, 0 ) != "A[fake]B[unfinished" || broken.Glyphs[1].Ink != SuperuserPrefixColor.White ) failures.Add( "Malformed markup ate literal text or leaked a named style." );
		var safe = new SBTextLine( "[wave amp=999 speed=1]A" + (char)8238 + (char)55296 + "B\n", "" );
		if ( Text( safe, 250 ) != "AB" || safe.Glyphs[0].Y > 8 || safe.Glyphs[0].Y < 7.9 ) failures.Add( "Unclosed wave failed to clamp bounds or sanitize control text." );
		var joined = char.ConvertFromUtf32( 128105 ) + (char)8205 + char.ConvertFromUtf32( 128187 );
		var clusters = new SBTextLine( "[rain]e" + (char)769 + joined + "X[/]", "" );
		if ( clusters.Glyphs.Count != 3 || clusters.Glyphs[1].Text != joined || clusters.Glyphs[1].SourceStart != 8 || clusters.Glyphs[1].SourceLength != joined.Length
			|| Colors( clusters, 0 ) != "#FF3333#00FF00#FFFF00" ) failures.Add( "A joined glyph or combining accent consumed extra animation positions." );
		var longLine = new SBTextLine( new string( 'A', 63 ) + joined + "X", "" );
		if ( longLine.Glyphs.Count != 64 || longLine.Glyphs[63].Text != joined ) failures.Add( "The glyph limit split the last cluster." );
	}

	static string Appearance( SBTextLine line, double time )
	{
		line.Sample( time );
		var result = "";
		foreach ( var glyph in line.Glyphs )
			result += glyph.Text + ":" + glyph.Ink + ":" + glyph.Opacity + ":" + glyph.X + ":" + glyph.Y + ";";
		return result;
	}

	static void AnimatedStyles( List<string> failures )
	{
		var names = "rainbow wave bounce shake jitter pulse fade breathe neon shimmer shine glitch flicker fire ice matrix typewriter sparkle";
		foreach ( var name in names.Split( ' ' ) )
		{
			var line = new SBTextLine( "[" + name + "]USER[/]", "#5374bf" );
			var first = Appearance( line, 0 );
			var changed = false;
			for ( int time = 60; time <= 1800 && !changed; time += 60 )
				changed = Appearance( line, time ) != first;
			if ( !changed || Appearance( line, 0 ) != first ) failures.Add( name + " must change visibly and return the same frame for the same elapsed time." );
		}
		var typography = new SBTextLine( "[bold weight=900]A[italic][shadow][outline]B[/][/][/][/]C", "" );
		var middle = typography.Glyphs[1];
		if ( typography.Animated || typography.Glyphs[0].Weight != 900 || typography.Glyphs[0].Italic || !middle.Italic || middle.Outline is null
			|| middle.Shadow is null || typography.Glyphs[2].Weight != 0 || typography.Glyphs[2].Shadow is not null ) failures.Add( "Nested static type styles leaked into adjacent letters." );
		var stopped = new SBTextLine( "[typewriter speed=0]VIP[/]", "" );
		if ( stopped.Animated || stopped.Glyphs[2].Opacity != 1 ) failures.Add( "A stopped typewriter must leave text readable." );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		Classic( failures );
		Gradients( failures );
		Syntax( failures );
		AnimatedStyles( failures );
		return failures;
	}
}
