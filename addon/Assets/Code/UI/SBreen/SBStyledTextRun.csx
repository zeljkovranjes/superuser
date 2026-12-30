/// <summary>A static run or one animated letter. Paint only changes the properties that differ.</summary>
public sealed class SBStyledTextRun
{
	Sandbox.UI.Label _label;
	SBTextGlyph _glyph;
	string _text;
	string _gradient;
	double _ink = -1;
	float _opacity = 1f;
	float _x;
	float _y;
	float _left;
	float _width;

	public SBStyledTextRun( Sandbox.UI.Panel parent, SBTextGlyph glyph, string text )
	{
		_glyph = glyph;
		_label = parent.AddChild( new Sandbox.UI.Label( "", "sb-style-glyph" ) );
		_label.IsRich = false;
		_label.Tokenize = false;
		_label.Text = text;
		_text = text;
		if ( glyph.Weight > 0 ) _label.Style.FontWeight = glyph.Weight;
		if ( glyph.Italic ) _label.AddClass( "sb-style-slant" );
		if ( glyph.Shadow is not null ) _label.Style.Set( "text-shadow", glyph.Shadow );
		if ( glyph.Outline is not null ) _label.Style.Set( "text-stroke", glyph.Outline );
	}

	// Only the first letter in each sliding field moves its track. A narrow container compresses
	// travel, not lettering: even at the far end a short word remains readable.
	public void PlaceTrack( bool calm )
	{
		var track = _label.Parent;
		var field = track.Parent;
		var font = field.ComputedStyle?.FontSize;
		if ( font is null ) return;
		// 0.6 of the text's size per column. The computed size is in screen pixels, and an em width would be scaled twice
		var width = _glyph.Field * 0.6f * font.Value.GetPixels( 0f ) * field.ScaleFromScreen;
		if ( width != _width )
		{
			field.Style.Width = Length.Pixels( width );
			_width = width;
		}
		var room = MathF.Max( 0f, field.Box.Rect.Width - track.Box.Rect.Width ) * track.ScaleFromScreen;
		var left = calm ? 0f : room * _glyph.Offset / (_glyph.Field - _glyph.Columns);
		if ( left == _left ) return;
		track.Style.Left = Length.Pixels( left );
		_left = left;
	}

	public void Present( bool calm )
	{
		var glyph = _glyph;
		if ( glyph.Animated )
		{
			var text = calm && glyph.SourceLength > 0 ? glyph.Original : glyph.Text;
			if ( _text != text ) { _label.Text = text; _text = text; }
		}
		if ( glyph.Gradient is not null )
		{
			if ( _gradient != glyph.Gradient ) _label.Style.Set( "color", glyph.Gradient );
		}
		else if ( _gradient is not null || glyph.Ink != _ink )
		{
			var ink = glyph.Ink;
			if ( _gradient is not null ) _label.Style.Set( "color", SuperuserPrefixColor.ToHex( ink ) );
			else _label.Style.FontColor = new Color( (float)SuperuserPrefixColor.Red( ink ), (float)SuperuserPrefixColor.Green( ink ),
				(float)SuperuserPrefixColor.Blue( ink ), (float)SuperuserPrefixColor.Alpha( ink ) );
			_ink = ink;
		}
		_gradient = glyph.Gradient;
		var opacity = calm ? 1f : (float)glyph.Opacity;
		var x = calm ? 0f : (float)Math.Clamp( glyph.X, -8.0, 8.0 );
		var y = calm ? 0f : (float)Math.Clamp( glyph.Y, -8.0, 8.0 );
		if ( opacity != _opacity ) { _label.Style.Opacity = opacity; _opacity = opacity; }
		if ( x != _x ) { _label.Style.Left = Length.Pixels( x ); _x = x; }
		if ( y != _y ) { _label.Style.Top = Length.Pixels( y ); _y = y; }
	}
}
