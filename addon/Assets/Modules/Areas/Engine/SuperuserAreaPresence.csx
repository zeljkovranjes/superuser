/// <summary>What the host remembers about one player for area rules: the area they are in, where they last stood with no entry rule against them (and their vehicle), and when they were last told or hurt.</summary>
public sealed class SuperuserAreaPresence
{
	public string Inside { get; set; } = "";
	public Vector3 Allowed { get; set; }
	public bool HasAllowed { get; set; }
	/// <summary>Carried in by a physgun into an area that lets carried players in: they may stay until they leave it.</summary>
	public bool Brought { get; set; }
	public Vector3 VehicleAllowed { get; set; }
	public bool HasVehicle { get; set; }
	public float HurtAt { get; set; }
	public float ToldAt { get; set; } = -100f;
	public float CombatAt { get; set; } = -100f;
	public Guid WeaponId { get; set; }
	public string WeaponName { get; set; } = "";
	public string WeaponPath { get; set; } = "";
	public bool NoNoclip { get; set; }
	public bool NoFire { get; set; }
	public Guid HeldId { get; set; }
	public int HeldStep { get; set; }
	public bool CanReturn { get; set; }
	public Vector3 Outside { get; set; }
	public Rotation Facing { get; set; }
	public Guid BlockedGrip { get; set; }
	public float ReleaseAt { get; set; }
}
