/// <summary>A decision exists for one pending selection. No call can loosen an earlier limit or change another subject.</summary>
public sealed class SBAppearanceRule
{
	public string Reason = "";
	public float Scale = float.MaxValue;
	public float Opacity;
	public int Effects = int.MaxValue;
	public string Subject;

	public void Deny( string reason )
	{
		if ( Reason != "" ) return;
		Reason = SBChatText.Clean( reason, 180 ).Trim();
		if ( Reason == "" ) Reason = "Appearance refused by server policy.";
	}

	public void Limit( List<SBValue> args )
	{
		if ( SBDataValue.Handle( args[0] ) != Subject ) throw new Exception( "Only the current candidate may be limited." );
		var scale = SuperuserArgumentParser.ReadNumber( args[1].Text );
		var opacity = SuperuserArgumentParser.ReadNumber( args[2].Text );
		var effects = SuperuserArgumentParser.ReadInteger( args[3].Text );
		if ( !(scale > 0 && opacity >= 0 && opacity <= 1 && effects >= 0 && effects <= int.MaxValue) )
			throw new Exception( "Expected positive scale, opacity from 0 to 1, and a nonnegative effect count." );
		Scale = Math.Min( Scale, (float)scale );
		Opacity = Math.Max( Opacity, (float)opacity );
		Effects = Math.Min( Effects, (int)effects );
	}
}
