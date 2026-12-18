/// <summary>Each picker entry draws as advertised, including on a normal tag and when copied from the guide.</summary>
public static class SuperuserPrefixPresetTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var palette = new SuperuserPrefixPalette( null );
		var letters = new SuperuserPrefixLetters( "[VIP]" );
		var glyphs = new SuperuserPrefixGlyphs();
		var runs = new SuperuserPrefixRuns();
		var shipped = SuperuserPrefixEffectPresets.All();
		shipped.AddRange( SuperuserPrefixEffectPresets.Templates() );
		foreach ( var item in shipped )
		{
			var result = SuperuserPrefixEffectCompiler.Compile( item.Source );
			if ( !result.Succeeded )
			{
				failures.Add( item.Id + ": " + result.Diagnostics[0].Describe( item.Source ) );
				continue;
			}

			string first = null;
			var changed = false;
			for ( var time = 0; time <= 480; time += 120 )
			{
				if ( !Draw( result.Program, letters, palette, time, glyphs ) )
				{
					failures.Add( item.Id + " failed to draw: " + result.Program.LastError.Message );
					break;
				}

				runs.Clear();
				for ( var i = 0; i < glyphs.Count; i++ ) runs.Add( glyphs.Text( i ), glyphs.Color( i ), glyphs.Offset( i ), glyphs.Bold( i ), glyphs.Italic( i ) );
				var markup = runs.Markup();
				first ??= markup;
				if ( first != markup ) changed = true;
			}

			if ( changed != item.IsAnimated || result.Program.IsAnimated != item.IsAnimated ) failures.Add( item.Id + " does not play as listed on [VIP]" );
		}

		Classic( failures, palette, "dots", "....", ".o.." );
		Classic( failures, palette, "stars", "****", "-+--" );
		Guide( failures, palette );
		return failures;
	}

	static void Classic( List<string> failures, SuperuserPrefixPalette palette, string id, string tag, string expected )
	{
		var style = SuperuserPrefixStyle.Parse( "preset:" + id );
		var result = SuperuserPrefixEffectCompiler.Compile( style.Source );
		var glyphs = new SuperuserPrefixGlyphs();
		var text = "";
		if ( result.Succeeded && Draw( result.Program, new SuperuserPrefixLetters( tag ), palette, 75, glyphs ) )
			for ( var i = 0; i < glyphs.Count; i++ ) text += glyphs.Text( i );
		if ( text != expected ) failures.Add( id + " lost the original bounce on " + tag );
	}

	// The same three lines shown in the copy field, through the custom-script path rather than preset lookup.
	static void Guide( List<string> failures, SuperuserPrefixPalette palette )
	{
		var style = SuperuserPrefixStyle.Parse( SuperuserPrefixEffectPresets.Aurora );
		var result = SuperuserPrefixEffectCompiler.Compile( style.Source );
		var letters = new SuperuserPrefixLetters( "VIP" );
		var glyphs = new SuperuserPrefixGlyphs();
		if ( !result.Succeeded || !Draw( result.Program, letters, palette, 0, glyphs ) || glyphs.Count != 3
			|| SuperuserPrefixColor.ToHex( glyphs.Color( 0 ) ) != "#8877FF" || glyphs.Bold( 0 )
			|| !Draw( result.Program, letters, palette, 800, glyphs ) || glyphs.Count != 3 || glyphs.Text( 0 ) != "V"
			|| SuperuserPrefixColor.ToHex( glyphs.Color( 0 ) ) != "#39EDBA" || !glyphs.Bold( 0 ) || glyphs.Bold( 2 )
			|| !Draw( result.Program, letters, palette, 1040, glyphs ) || glyphs.Count != 3 || glyphs.Text( 2 ) != "P"
			|| SuperuserPrefixColor.ToHex( glyphs.Color( 2 ) ) != "#39EDBA" || !glyphs.Bold( 2 ) || glyphs.Bold( 0 )
			|| !Draw( result.Program, letters, palette, 1600, glyphs ) || glyphs.Count != 3 || SuperuserPrefixColor.ToHex( glyphs.Color( 0 ) ) != "#8877FF" )
			failures.Add( "The guide's Aurora example must move a bold mint crest 120 ms per letter and return to violet after 1600 ms." );
	}

	static bool Draw( SuperuserPrefixEffectProgram program, SuperuserPrefixLetters letters, SuperuserPrefixPalette palette, int time, SuperuserPrefixGlyphs glyphs ) =>
		program.Render( letters, "tag", time, 7, palette, "Alice", letters.Text, glyphs, SuperuserPrefixEffectProgram.MaximumWork );
}
