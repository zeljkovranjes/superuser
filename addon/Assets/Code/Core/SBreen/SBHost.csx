/// <summary>Only calls from the sBreen catalog can cross this boundary. The host still checks authority.</summary>
public class SBHost
{
	public virtual SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		throw new Exception( "Denied sBreen call: " + name );
	}
}
