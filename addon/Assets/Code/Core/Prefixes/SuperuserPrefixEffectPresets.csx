/// <summary>
/// Shipped effects and editable examples. The classic effects port github.com/zeljkovranjes/waw-color-tags.
/// Keep line breaks explicit: in-game Breen can include raw string delimiters in constructor arguments.
/// </summary>
public static class SuperuserPrefixEffectPresets
{
	/// <summary>The complete example in the editor's guide, also available from Start from.</summary>
	public const string Aurora = "glow = wave(t - i * 120, 1600)\n"
		+ "color = mix(#8877ff, #39edba, glow)\n"
		+ "bold = glow > 0.85";

	/// <summary>All the shipped presets, including the original ids used in saved prefixes.</summary>
	public static List<SuperuserPrefixEffectPreset> All() => new List<SuperuserPrefixEffectPreset>
	{
		new SuperuserPrefixEffectPreset( "rain", "Rain", "Palette colors scroll one letter every 100 ms.", true,
			"// Each letter takes the next palette color.\ncolor = palette[floor(t / 100) + i]", "rain" ),
		new SuperuserPrefixEffectPreset( "cycl", "Cycle", "Palette colors wipe across the text, one letter every 100 ms.", true,
			"// A new color wipes across the text, then the next color follows.\n"
			+ "step = floor(t / 100)\nbase = floor(step / L)\nedge = step % L\n"
			+ "color = palette[i < edge ? base : base - 1]", "cycl" ),
		new SuperuserPrefixEffectPreset( "cyln", "Scanner", "A red eye sweeps back and forth, slowing at each end.", true,
			"// One red letter scans back and forth.\neye = floor((cos(t * 0.004) + 1) * 0.5 * L)\n"
			+ "color = i == eye ? red : white", "cyln" ),
		new SuperuserPrefixEffectPreset( "move", "Slide", "The text slides sideways and bounces back.", true,
			"// Slide inside a 40-letter field. Lower it for short lines.\nfield = 40\n"
			+ "offset = floor((1 - abs(sin(t * 0.004))) * max(0, field - L))", "move" ),
		new SuperuserPrefixEffectPreset( "dots", "Bouncing dot", "A cyan highlight bounces along the text. Try .... for a bouncing o.", true,
			"hit = i == pingpong(t / 75, L)\nif ch == \".\" {\n\tchar = hit ? \"o\" : \".\"\n} else if hit {\n\tcolor = cyan\n\tbold = true\n}", "...." ),
		new SuperuserPrefixEffectPreset( "stars", "Bouncing plus", "A gold highlight bounces along the text. Try **** for a bouncing +.", true,
			"hit = i == pingpong(t / 75, L)\nif ch == \"*\" {\n\tchar = hit ? \"+\" : \"-\"\n} else if hit {\n\tcolor = #ffc352\n\titalic = true\n}", "****" ),
		new SuperuserPrefixEffectPreset( "aurora", "Aurora", "A violet-to-mint wave with a bold crest.", true, Aurora, null ),
		new SuperuserPrefixEffectPreset( "comet", "Comet", "A bright gold spark leaves a fading amber trail.", true,
			"tail = (floor(t / 100) - i) % (L + 4)\n"
			+ "color = mix(#df753d, #fffbc2, 1 - tail / 4)\nbold = tail == 0", null ),
		new SuperuserPrefixEffectPreset( "heartbeat", "Heartbeat", "Two rose pulses, then a short rest.", true,
			"beat = t % 1200\npulse = beat < 480 ? wave(beat, 240) : 0\n"
			+ "color = mix(#dc4567, #ffcfde, pulse)\nbold = pulse > 0.6", null ),
		new SuperuserPrefixEffectPreset( "duet", "Duet", "Alternating letters trade blue and peach, leaning in turn.", true,
			"turn = (i + floor(t / 360)) % 2 == 0\ncolor = turn ? #70bfff : #ffb58c\nitalic = turn", null ),
		new SuperuserPrefixEffectPreset( "red", "Red", "Solid red, WaW's ^1 (RED).", false, "// RED: solid ^1.\nred", "RED" ),
		new SuperuserPrefixEffectPreset( "green", "Green", "Solid green, WaW's ^2 (GRN).", false, "// GRN: solid ^2.\ngreen", "GRN" ),
		new SuperuserPrefixEffectPreset( "yellow", "Yellow", "Solid yellow, WaW's ^3 (YELW).", false, "// YELW: solid ^3.\nyellow", "YELW" ),
		new SuperuserPrefixEffectPreset( "blue", "Blue", "Solid blue, WaW's ^4 (BLUE).", false, "// BLUE: solid ^4.\nblue", "BLUE" ),
		new SuperuserPrefixEffectPreset( "cyan", "Cyan", "Solid cyan, WaW's ^5 (CYAN).", false, "// CYAN: solid ^5.\ncyan", "CYAN" ),
		new SuperuserPrefixEffectPreset( "pink", "Pink", "Solid pink, WaW's ^6, used for any other tag.", false, "// Any other WaW tag: solid ^6.\npink", null ),
		new SuperuserPrefixEffectPreset( "white", "Plain", "Plain white text.", false, "// Plain white, WaW's ^7.\nwhite", null ),
	};

	/// <summary>Starting points for new scripts.</summary>
	public static List<SuperuserPrefixEffectPreset> Templates() => new List<SuperuserPrefixEffectPreset>
	{
		new SuperuserPrefixEffectPreset( "solid", "Solid color", "One color for every letter.", false,
			"// Type a color name (red, cyan, pink ...) or a hex color.\n#ff8800", null ),
		new SuperuserPrefixEffectPreset( "gradient", "Gradient", "Blends from the first palette color to the second.", false,
			"// Blend from left to right.\ncolor = mix(palette[0], palette[1], i / max(1, L - 1))", null ),
		new SuperuserPrefixEffectPreset( "rainbow", "Rainbow scroll", "A smooth rainbow that scrolls along the text.", true,
			"// Raise speed to scroll faster, spread to squeeze the colors.\nspeed = 0.2\nspread = 30\n"
			+ "color = hsv(t * speed + i * spread, 1, 1)", null ),
		new SuperuserPrefixEffectPreset( "wipe", "Wipe", "Palette colors wipe across the text one after another.", true,
			"// Each palette color wipes across the text, one letter every step.\nstep = floor(t / 100)\nedge = step % L\n"
			+ "color = palette[i < edge ? floor(step / L) : floor(step / L) - 1]", null ),
		new SuperuserPrefixEffectPreset( "scanner", "Scanner", "One highlighted letter sweeps back and forth.", true,
			"// One letter in the first palette color sweeps back and forth.\neye = floor((cos(t * 0.004) + 1) * 0.5 * L)\n"
			+ "if i == eye {\n\tcolor = palette[0]\n\tbold = true\n}", null ),
		new SuperuserPrefixEffectPreset( "blink", "Blink", "Fades the text in and out.", true,
			"// The second wave argument is the cycle length in ms.\ncolor = palette[0]\nalpha = 0.25 + 0.75 * wave(t, 1000)", null ),
		new SuperuserPrefixEffectPreset( "typewriter", "Typewriter", "Types the text out one letter at a time, then starts again.", true,
			"// Type one letter every 120 ms, wait a moment, then start over.\ntyped = floor(t / 120) % (L + 8)\nhidden = i >= typed", null ),
	};

	/// <summary>The preset with this id, or null.</summary>
	public static SuperuserPrefixEffectPreset Find( string id )
	{
		foreach ( var preset in All() )
			if ( preset.Id == id ) return preset;
		return null;
	}
}
