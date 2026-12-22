/// <summary>Opt-in keyboard names, not action names. Movement, chat, console, modifiers and both Enter keys stay with the game.</summary>
public static class SBBindKeys
{
	public static bool Allowed( string normalized )
	{
		if ( string.IsNullOrEmpty( normalized ) || normalized.Length > 10 ) return false;
		if ( normalized.Length == 1 ) return "bcefghijklmnopqrtvxz0123456789[]-=".Contains( normalized );
		if ( normalized.Length == 4 && normalized.StartsWith( "kp_" ) ) return normalized[3] >= '0' && normalized[3] <= '9';
		return normalized == "home" || normalized == "end" || normalized == "pgup" || normalized == "pgdn" || normalized == "del" || normalized == "pause";
	}
}
