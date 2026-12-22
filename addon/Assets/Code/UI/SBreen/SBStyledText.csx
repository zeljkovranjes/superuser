/// <summary>Literal, non-interactive styled text for any script-owned view. Layout is built only on a source change.</summary>
public sealed class SBStyledText : Sandbox.UI.Panel
{
	string _source;
	string _rankColor, _baseColor;
	bool _combined;
	SBTextLine _line;
	List<SBStyledTextRun> _moving = new List<SBStyledTextRun>();
	List<SBStyledTextRun> _tracks = new List<SBStyledTextRun>();
	double _start;
	bool _calm;

	public SBStyledText()
	{
		StyleSheet.Load( "/Code/UI/SBreen/SBStyledText.scss" );
		AddClass( "sb-styled-text" );
		AddClass( "sb-style-empty" );
	}

	public void Show( string source, string rankColor, string baseColor = null, bool combined = false )
	{
		source ??= "";
		if ( source == _source && _rankColor == rankColor && _baseColor == baseColor && _combined == combined ) return;
		if ( _source != source ) _start = RealTime.NowDouble;
		_source = source;
		_rankColor = rankColor;
		_baseColor = baseColor;
		_combined = combined;
		DeleteChildren( true );
		_moving.Clear();
		_tracks.Clear();
		_line = source == "" ? null : new SBTextLine( source, rankColor, baseColor, combined );
		var empty = _line is null || _line.Glyphs.Count == 0;
		SetClass( "sb-style-empty", empty );
		if ( empty ) return;
		_calm = SuperuserMotion.Calm( this );
		if ( !_calm && _line.Animated ) _line.Sample( (RealTime.NowDouble - _start) * 1000.0 );
		var glyphs = _line.Glyphs;
		Sandbox.UI.Panel host = this;
		var end = 0;
		for ( int i = 0; i < glyphs.Count; i++ )
		{
			var glyph = glyphs[i];
			var slide = i >= end && glyph.Field > 0;
			if ( i >= end ) host = this;
			if ( slide )
			{
				var field = AddChild<Sandbox.UI.Panel>( "sb-style-field" );
				field.Style.Set( "width", SuperuserArgumentParser.Format( glyph.Field * 0.6 ) + "em" );
				host = field.AddChild<Sandbox.UI.Panel>( "sb-style-track" );
				end = i + glyph.Columns;
			}
			var text = glyph.Text;
			if ( i + 1 < glyphs.Count && glyph.CanJoin( glyphs[i + 1] ) )
			{
				var buffer = new StringBuilder();
				buffer.Append( text );
				while ( i + 1 < glyphs.Count && glyph.CanJoin( glyphs[i + 1] ) )
				{
					i++;
					buffer.Append( glyphs[i].Text );
				}
				text = buffer.ToString();
			}
			var run = new SBStyledTextRun( host, glyph, text );
			run.Present( _calm );
			if ( glyph.Animated ) _moving.Add( run );
			if ( slide ) _tracks.Add( run );
		}
	}

	public override void Tick()
	{
		base.Tick();
		if ( _moving.Count == 0 && _tracks.Count == 0 || !IsVisible ) return;
		var calm = SuperuserMotion.Calm( this );
		var changed = calm != _calm;
		if ( !calm || changed )
		{
			if ( _line.Sample( calm ? 0.0 : (RealTime.NowDouble - _start) * 1000.0 ) || changed )
				foreach ( var run in _moving ) run.Present( calm );
		}
		_calm = calm;
		foreach ( var track in _tracks ) track.PlaceTrack( calm );
	}
}
