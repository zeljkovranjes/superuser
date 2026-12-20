/// <summary>One host-side subscription. Begin/End replace a spawn's requested effects as a unit.</summary>
public class SBContactGame
{
	const string Missing = "This game does not support contact effects.";
	public SBContactRow Issuer;
	public virtual Connection Actor( GameObject item ) => throw new Exception( Missing );
	public virtual string Family( GameObject root ) => throw new Exception( Missing );
	public virtual bool Held( GameObject item ) => throw new Exception( Missing );
	public virtual void Release( GameObject item ) => throw new Exception( Missing );
	public virtual bool Free( Connection actor, SBContactRow issuer ) => throw new Exception( Missing );
	public virtual float Combat( Connection actor ) => throw new Exception( Missing );
	public virtual void Begin( Connection actor, float dt ) => throw new Exception( Missing );
	public virtual void End( Connection actor ) => throw new Exception( Missing );
	public virtual void Exit( Connection actor ) => throw new Exception( Missing );
	public virtual void Effect( Connection actor, string name, List<SBValue> args, string phase, string shape ) => throw new Exception( Missing );
	public virtual void Tick( float now ) => throw new Exception( Missing );
	public virtual void Stop() => throw new Exception( Missing );
}
