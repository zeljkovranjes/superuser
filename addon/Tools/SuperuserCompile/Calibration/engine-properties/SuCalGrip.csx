/// <summary>0.1.26: five panels overrode Panel.WantsDrag. That kept every addon's scripts off Breen's fast loader, and addons
/// with a base class that overrides an update method stopped loading next to Superuser (sbox-public#12936).</summary>
public sealed class SuCalGrip : Sandbox.UI.Panel
{
	public override bool WantsDrag => true; // expect SU_ENGINE_PROPERTY

	public override void Tick()
	{
		base.Tick();
	}
}

public class SuCalSource
{
	public virtual int Count => 0;
}

// A property of a script base is fine
public sealed class SuCalList : SuCalSource
{
	public override int Count => 1;
}
