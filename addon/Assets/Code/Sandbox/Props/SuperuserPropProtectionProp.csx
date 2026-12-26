/// <summary>
/// What the host knows about one spawned object's root: whose it is (by Steam ID, so it stays theirs after they
/// leave), its shield (the real health while the prop is held unbreakable) and why it passes through players.
/// </summary>
public sealed class SuperuserPropProtectionProp
{
	/// <summary>How long a physgun hold the host only sees through Sandbox's per-tick grab check counts as held.</summary>
	const float GrabSeconds = 0.3f;

	public SuperuserPropProtectionProp( GameObject root )
	{
		Root = root;
		Id = root.Id;
		TrackedAt = RealTime.Now;
	}

	public GameObject Root { get; private set; }
	public Guid Id { get; private set; }
	public int Slot { get; set; }
	public float TrackedAt { get; private set; }

	/// <summary>The owner's Steam ID; "" for something nobody owns (map props the host only follows for prop kills).</summary>
	public string Owner { get; set; } = "";
	public string OwnerName { get; set; } = "";

	/// <summary>A paste may report several objects sharing this root. Count it once, never when the ownership scan rediscovers it.</summary>
	public bool SpawnCounted { get; set; }

	/// <summary>Late discovery also needs evidence of a player creation, not just an Ownable attached to the world.</summary>
	public bool Created => SpawnCounted || (IsOwned && Root.Tags.Has( "removable" ));

	/// <summary>Scratch counters for a host physics sample. Only a body actually stopped by us needs a restore entry.</summary>
	public int Awake { get; set; }
	public bool InvalidBody { get; set; }
	public List<Rigidbody> Stopped { get; set; }
	public bool StoppedForSpeed { get; set; }

	/// <summary>Previous high-speed observation, for pass-through between samples.</summary>
	public float FastUntil { get; set; } = -1f;

	/// <summary>Held indirectly by a joint, refreshed while its source stays held. Never treated as a fresh direct grab.</summary>
	public float LinkedAt { get; set; } = -1000f;
	public float CheckedLinksAt { get; set; } = -1000f;

	/// <summary>The prop's Prop component when it has one (only those have health to shield).</summary>
	public Prop Body { get; set; }

	/// <summary>Whether its Prop health is held at 0 (unbreakable) with the real health kept in <see cref="RealHealth"/>.</summary>
	public bool Shielded { get; set; }
	public float RealHealth { get; set; }

	/// <summary>Opened by an allowed hit: real health until this time (RealTime), with others' hits undone.</summary>
	public float OpenUntil { get; set; }
	public float LastHealth { get; set; }
	public bool IsOpen { get; set; }

	/// <summary>Seen catching fire; <see cref="FireAllowed"/> when someone allowed lit it (then the fire's damage counts, credited to <see cref="IgniterId"/>).</summary>
	public bool Burning { get; set; }
	public bool FireAllowed { get; set; }
	/// <summary>The Steam ID of the player credited with an allowed fire.</summary>
	public string IgniterId { get; set; } = "";

	/// <summary>Spawned inside a player: passes through players until nobody is inside it.</summary>
	public bool Ghost { get; set; }

	/// <summary>Held by a physgun or by hand on this machine's own events.</summary>
	public bool Held { get; set; }

	/// <summary>Frozen and passing through everything as last seen before anyone drove it: a refused drive goes back to this.</summary>
	public bool WasFrozen { get; set; }
	public bool WasNoclip { get; set; }

	/// <summary>Moving bodies when lag was last traced to its source.</summary>
	public int Load;

	/// <summary>When Sandbox last asked to keep moving it for a joined player's physgun (RealTime): the host's only sign of such a hold.</summary>
	public float GrabSeenAt { get; set; } = -1000f;

	/// <summary>When it was last let go (RealTime); prop kills count for a while after.</summary>
	public float DroppedAt { get; set; } = -1000f;

	/// <summary>Whether the pass-through tag on it is ours (so we never take away one a player set).</summary>
	public bool TagAdded { get; set; }

	public bool IsOwned => Owner != "";

	/// <summary>Held right now, by the host's player or (through the grab checks) a joined one.</summary>
	public bool DirectHold( float now ) => Held || now - GrabSeenAt < GrabSeconds;

	public bool IsHeld( float now ) => DirectHold( now ) || now - LinkedAt < GrabSeconds;

	/// <summary>Held now or let go within this many seconds.</summary>
	public bool IsRecent( float now, float window ) => IsHeld( now ) || now - DroppedAt < window || now - GrabSeenAt < window || now - LinkedAt < window;
}
