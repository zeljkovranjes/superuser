/// <summary>Addon API. Something a player is about to do in the game. Superuser.Cancel() stops it.</summary>
public sealed class SuperuserPlayerEvent
{
	/// <summary>In Sandbox: prop_spawn, tool, weapon.pickup or weapon.equip.</summary>
	public string Name { get; private set; }
	public Connection Player { get; private set; }

	/// <summary>The object it is about, or null.</summary>
	public GameObject Target { get; private set; }

	/// <summary>The tool used; for prop_spawn the kind of spawn. "" when there is none.</summary>
	public string Tool { get; private set; }

	/// <summary>The model, entity or weapon it is about, or "".</summary>
	public string Asset { get; private set; }

	internal SuperuserPlayerEvent( string name, Connection player, GameObject target, string tool, string asset )
	{
		Name = name ?? "";
		Player = player;
		Target = target;
		Tool = tool ?? "";
		Asset = asset ?? "";
	}
}
