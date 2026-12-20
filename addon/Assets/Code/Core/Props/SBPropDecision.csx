/// <summary>One bounded event result. A later subscriber may only make it more restrictive.</summary>
public sealed class SBPropDecision
{
	public bool Denied { get; private set; }
	public string Reason { get; private set; } = "";
	public float Maximum { get; private set; }

	public void Deny( string reason )
	{
		if ( Denied ) return;
		Denied = true;
		Reason = string.IsNullOrWhiteSpace( reason ) ? "Blocked by a server rule." : reason;
	}

	public void Clamp( double value )
	{
		if ( !(value >= 0 && value <= 10000) ) throw new Exception( "Expected a limit from 0 to 10000." );
		if ( value > 0 && (Maximum == 0 || value < Maximum) ) Maximum = (float)value;
	}
}
