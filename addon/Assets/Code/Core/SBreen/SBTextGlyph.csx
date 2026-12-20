/// <summary>One persistent glyph slot. Nothing here changes the width of the surrounding line during playback.</summary>
public sealed class SBTextGlyph
{
	public int SourceStart;
	public int SourceLength;
	public string Original;
	public string Text;
	public double Ink;
	public string Gradient;
	public double X;
	public double Y;
	public double Opacity;
	public int Offset;
	public int Field;
	public int Columns;
	public int Weight;
	public bool Italic;
	public string Shadow;
	public string Outline;
	public bool Animated;
	public bool CanJoin( SBTextGlyph other )
	{
		return !Animated && !other.Animated && Field == 0 && other.Field == 0 && Gradient is null && other.Gradient is null
			&& Ink == other.Ink && Weight == other.Weight && Italic == other.Italic && Shadow == other.Shadow && Outline == other.Outline
			&& Opacity == other.Opacity && X == other.X && Y == other.Y;
	}

	public void Reset( double ink )
	{
		Text = Original;
		Ink = ink;
		Gradient = null;
		X = 0;
		Y = 0;
		Opacity = 1;
		Offset = 0;
	}

	public void Paint( double ink )
	{
		Ink = ink;
		Gradient = null;
	}
}
