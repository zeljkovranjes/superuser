/// <summary>A binding keeps this reference until withdrawal. Null input is unavailable; an empty string is a value.</summary>
public sealed class SBPublicCell
{
	public string Text = "";
	public double Number;
	public bool Numeric, Available;
	public int Revision;

	public void Set( string text )
	{
		if ( text is null ) { Clear(); return; }
		if ( Available && Text == text ) return;
		Available = true;
		Text = text;
		Numeric = SuperuserArgumentParser.IsNumber( text );
		Number = Numeric ? SuperuserArgumentParser.ReadNumber( text ) : 0;
		Revision++;
	}

	// Keep writes on the cell: repeated cross-script field assignments cost more in Breen.
	public void Whole( int value )
	{
		if ( Numeric && Number == value ) return;
		Number = value;
		Text = value.ToString();
		Available = true;
		Numeric = true;
		Revision++;
	}

	public void Clear()
	{
		if ( !Available ) return;
		Text = "";
		Number = 0;
		Available = false;
		Numeric = false;
		Revision++;
	}
}
