/// <summary>An addon without a service bridge can mark its own active host component's object.
/// Ident is assigned by host code, never a serialized scene property or a network field.</summary>
public sealed class SBAddonMarker : Component
{
	public string Ident;

	public bool Present() => Active && !GameObject.IsDestroyed && GameObject.Network.Owner is null && SBRequirements.IsIdent( Ident );
}
