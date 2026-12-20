/// <summary>One authority per host for exclusive, revocable player interactions.</summary>
public class SBInteractions
{
	const string Missing = "This game does not support player interactions.";
	public virtual SBValue Call( SBInstance script, string name, List<SBValue> args, string permission ) => throw new Exception( Missing );
	public virtual void Refresh( SBInstance script ) => throw new Exception( Missing );
	public virtual void Leave( Connection player ) => throw new Exception( Missing );
	public virtual void Stop( SBInstance script ) => throw new Exception( Missing );
	public virtual bool PrivateChat() => throw new Exception( Missing );
	public virtual SBSession Channel( Connection player ) => throw new Exception( Missing );
}
