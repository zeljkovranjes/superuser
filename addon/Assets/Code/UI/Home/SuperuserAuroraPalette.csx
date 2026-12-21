/// <summary>Home and Settings share the same local colours, even in separate windows.</summary>
public sealed class SuperuserAuroraPalette
{
	public const int SeedCount = 10000;
	public const string ShuffleKey = "menu/shuffle-aurora";
	SuperuserUiMemory _memory;
	string _key;
	List<Sandbox.UI.Panel> _roots = new List<Sandbox.UI.Panel>();
	Sandbox.UI.StyleSheet _sheet;

	public int DefaultSeed { get; private set; }
	public int Seed { get; private set; } = -1;
	public int Pattern { get; private set; }
	public Color Left { get; private set; }
	public Color Middle { get; private set; }
	public Color Right { get; private set; }
	public Color Accent { get; private set; }

	public SuperuserAuroraPalette( SuperuserUiMemory memory, string steamId )
	{
		_memory = memory;
		_key = "home/aurora/" + steamId;
		DefaultSeed = SuperuserPrefixSeed.Of( steamId ) % SeedCount;
		var saved = memory.ReadNumber( _key, -1 );
		Set( saved >= 0 && saved < SeedCount ? saved : DefaultSeed );
	}

	static int PatternFor( int seed ) => ((seed * 6719 + 1373) % SeedCount) * 6 / SeedCount;
	static float HueFor( int seed ) => (seed * 3819 % SeedCount) * (360f / SeedCount);

	public void Shuffle()
	{
		// Don't consume game RNG. Skip similar colours across the hue seam as well as repeated patterns.
		var next = (Guid.NewGuid().GetHashCode() & 0x7fffffff) % SeedCount;
		var hue = HueFor( Seed );
		for ( int i = 0; i < SeedCount; i++ )
		{
			var distance = MathF.Abs( HueFor( next ) - hue );
			if ( distance >= 60f && distance <= 300f && PatternFor( next ) != Pattern ) break;
			next = (next + 1) % SeedCount;
		}
		Set( next );
	}

	public void Set( int seed )
	{
		if ( seed == Seed ) return;
		Seed = seed;
		Pattern = PatternFor( seed );
		var hue = HueFor( seed );
		var spread = 36f + seed % 29;
		Left = new ColorHsv( (hue + spread) % 360f, 0.64f, 1f, 1f ).ToColor();
		Middle = new ColorHsv( hue, 0.75f, 1f, 1f ).ToColor();
		Right = new ColorHsv( (hue + 360f - spread) % 360f, 0.80f, 0.97f, 1f ).ToColor();
		Accent = Lift( Middle );
		_memory.Write( _key, seed.ToString() );
		if ( _roots.Count > 0 ) Restyle();
	}

	public static Color Readable( float hue ) => Lift( new ColorHsv( hue, 0.75f, 1f, 1f ).ToColor() );

	static Color Lift( Color hue )
	{
		var lift = (0.72f - (0.213f * hue.r + 0.715f * hue.g + 0.072f * hue.b)).Clamp( 0.13f, 0.48f );
		return Color.Lerp( hue, Color.White, lift );
	}

	// s&box bakes SCSS variables during parsing. Change one shared sheet, not every control in every window.
	public void Attach( Sandbox.UI.Panel root )
	{
		Prune();
		if ( _roots.Contains( root ) ) return;
		_roots.Add( root );
		if ( _sheet is null ) Restyle();
		else root.StyleSheet.Add( _sheet );
	}

	void Prune()
	{
		for ( int i = _roots.Count - 1; i >= 0; i-- )
		{
			if ( !_roots[i].IsValid() ) _roots.RemoveAt( i );
		}
	}

	void Restyle()
	{
		Prune();
		var ink = Color.Lerp( Accent, Color.White, 0.46f );
		var next = Sandbox.UI.StyleSheet.FromString( "$seed: " + SuperuserColours.Hex( Accent ) + ";\n$seed-ink: " + SuperuserColours.Hex( ink ) + ";\n@import \"/Code/UI/Controls/SuperuserAccent.scss\";" );
		for ( int i = 0; i < _roots.Count; i++ )
		{
			var collection = _roots[i].StyleSheet;
			if ( _sheet is not null ) collection.Remove( _sheet );
			collection.Add( next );
		}
		if ( _sheet is not null ) _sheet.Release();
		_sheet = next;
	}
}
