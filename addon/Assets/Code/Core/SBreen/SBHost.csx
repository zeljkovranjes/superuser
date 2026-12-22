/// <summary>Only calls from the sBreen catalog can cross this boundary. The host still checks authority.</summary>
public class SBHost
{
	/// <summary>Script calls already open when the VM made this host call. A nested module run starts from here.</summary>
	public int Stack;
	public virtual SBPublicCell Cell( string steamId, string key ) => null;
	public virtual string Title( string kind, string key ) => "";
	public virtual int Withdrawal => 0;
	public virtual string Value( string steamId, string key ) => Cell( steamId, key )?.Text ?? "";
	public virtual SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		throw new Exception( "Denied sBreen call: " + name );
	}
}
