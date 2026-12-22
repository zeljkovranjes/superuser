/// <summary>Timing starts once the dialog has a layout. A stationary click-through can never approve it.</summary>
public sealed class SBGuiConsent
{
	double _ready = -1;
	bool _outside;
	float _x, _y;
	public bool Enabled;
	public bool Update( double now, bool drawn, bool hover, float x, float y )
	{
		if ( !drawn ) { _ready = -1; _outside = false; Enabled = false; return false; }
		if ( _ready < 0 ) _ready = now + 1.5;
		if ( now < _ready ) return false;
		if ( !hover ) { _outside = true; _x = x; _y = y; }
		else if ( _outside && (_x != x || _y != y) ) Enabled = true;
		return Enabled;
	}
}
