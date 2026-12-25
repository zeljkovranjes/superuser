/// <summary>One packed animation state: name=number, name:word and name@x,y,z, separated by semicolons. Engine-free, so a recording can outlive a graph.</summary>
public sealed class SBPoseState
{
	public const int Maximum = 128;
	public Dictionary<string, double> Numbers = new Dictionary<string, double>();
	public Dictionary<string, string> Words = new Dictionary<string, string>();
	public Dictionary<string, SBGeometry> Points = new Dictionary<string, SBGeometry>();

	// One-frame triggers. A periodic sample catches them by luck and would then hold them until the next one.
	public static bool IsPulse( string name ) => name == "b_attack" || name == "b_jump" || name == "b_deploy" || name == "b_reload" || name == "b_reload_cancel";

	public static bool IsName( string name )
	{
		if ( name.Length == 0 || name.Length > 48 ) return false;
		foreach ( var c in name ) if ( !(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9') && c != '_' ) return false;
		return true;
	}

	/// <summary>Three decimals are finer than a graph can show. Zero is left out: a missing number reads as zero.</summary>
	public static string Number( string name, double value )
	{
		var rounded = Math.Round( value, 3 );
		return !double.IsFinite( rounded ) || rounded == 0 || Math.Abs( rounded ) > 1000000 ? "" : name + "=" + SuperuserArgumentParser.Format( rounded );
	}

	public static SBPoseState Read( string text )
	{
		var state = new SBPoseState();
		if ( string.IsNullOrEmpty( text ) ) return state;
		var count = 0;
		foreach ( var item in text.Split( ';' ) )
		{
			if ( ++count > Maximum ) break;
			var at = item.IndexOfAny( new char[] { '=', ':', '@' } );
			if ( at <= 0 || !IsName( item.Substring( 0, at ) ) ) continue;
			var name = item.Substring( 0, at );
			var value = item.Substring( at + 1 );
			if ( item[at] == '=' ) { if ( SuperuserArgumentParser.IsNumber( value ) ) state.Numbers[name] = SuperuserArgumentParser.ReadNumber( value ); }
			else if ( item[at] == ':' ) { if ( IsName( value ) ) state.Words[name] = value; }
			else if ( SBGeometry.Single( value ) is SBGeometry point ) state.Points[name] = point;
		}
		return state;
	}

	/// <summary>A number between two states. Angles in degrees take the short way round.</summary>
	public double Blend( SBPoseState next, string name, double mix )
	{
		var a = Numbers.ContainsKey( name ) ? Numbers[name] : 0;
		var b = next.Numbers.ContainsKey( name ) ? next.Numbers[name] : 0;
		if ( name.StartsWith( "b_" ) ) return mix < 0.5 ? a : b;
		var span = b - a;
		if ( name.EndsWith( "_yaw" ) && Math.Abs( span ) > 180 ) span = Math.IEEERemainder( span, 360 );
		return a + span * mix;
	}
}
