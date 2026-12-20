/// <summary>One scene service, shared by the active subscribers. Rebuild at lifecycle boundaries, not on tick.</summary>
public class SBPropHost
{
	const string Missing = "No ownership adapter is available for this game.";
	public virtual void Install( SuperuserHostState state, List<SBInstance> users, bool start ) => throw new Exception( Missing );
	public virtual void Stop() => throw new Exception( Missing );
	public virtual void Join( Connection player ) => throw new Exception( Missing );
	public virtual void Leave( Connection player ) => throw new Exception( Missing );
	public virtual void Execute( string operation, List<SBValue> args, Connection caller, SBProgram program ) => throw new Exception( Missing );
	public virtual string MenuPage( Connection caller, string list, string key, string search, int page ) => throw new Exception( Missing );
	public SBInstance First;

	public void Refresh( List<SBInstance> active )
	{
		var users = new List<SBInstance>();
		foreach ( var module in active ) if ( !module.Failed && module.Binding is not null ) users.Add( module );
		if ( users.Count == 0 )
		{
			if ( First is not null ) Stop();
			First = null;
			return;
		}
		Install( users[0].State, users, First is null );
		First = users[0];
	}
}
