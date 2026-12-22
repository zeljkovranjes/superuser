/// <summary>Request fields never select permission, command, target type or player identity.</summary>
public static class SBMenuGuard
{
	public static bool CanHost( bool online, bool host ) => !online || host;
	public static bool Inherited( bool online, bool host, bool wasClient ) => online && (!host || wasClient);
	public static bool KeyInput( bool suspended, bool typing, bool cursor ) => !suspended && !typing && !cursor;
	public static bool Offered( Guid current, Guid presented, int mask, int slot, int count ) => current != Guid.Empty && presented == current
		&& slot >= 0 && slot < count && slot < 16 && (mask & (1 << slot)) != 0;

	public static bool Target( string kind, string actor, string owner, bool playerBody, bool allowed ) => actor is not null && owner is not null
		&& (kind == "prop" ? owner == actor : kind == "player" && playerBody && allowed);

	public static bool InReach( float distance, float center, float forward, bool obstruction ) => !obstruction && distance >= 0f && distance <= 512f
		&& center >= 0f && center <= 512f && forward > 0f;
}
