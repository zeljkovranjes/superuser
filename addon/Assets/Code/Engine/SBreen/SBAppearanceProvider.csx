/// <summary>Opt-in host bridge. Only the host constructs the output objects: SBAppearanceInfo for Get and
/// List&lt;SBAppearanceInfo&gt; for Sources. Breen base signatures use engine types across addon loads.
/// Mutations affect the current session only and return an empty string on success or a refusal reason.</summary>
public class SBAppearanceProvider
{
	const string Missing = "This host has no active appearance provider.";
	public virtual string Ident() => throw new Exception( Missing );
	public virtual bool Active() => false;
	public virtual void Get( Connection player, object into ) { throw new Exception( Missing ); }
	public virtual void Sources( object into ) { throw new Exception( Missing ); }
	public virtual string Reset( Connection player, string reason ) => Missing;
	public virtual string Apply( Connection player, string modelPath, string sourceId ) => Missing;
	public virtual string Release( Connection player ) => Missing;
	public virtual string StripEffects( Connection player ) => Missing;
	public virtual void Revalidate() { throw new Exception( Missing ); }
	public virtual void Clear() { throw new Exception( Missing ); }
}
