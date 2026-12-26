/// <summary>Aggregate low-level subscriptions. No script runs in the physics integrator.</summary>
public class SBPropPolicy
{
	public const string PropKillOff = "off";
	public const string PropKillNoDamage = "no_damage";
	public const string PropKillPassThrough = "pass_through";
	public const string AfterLeaveRemove = "remove";
	public const string AfterLeaveUnlock = "unlock";
	public const string ReliefFreeze = "freeze";
	public const string ReliefRemove = "remove";

	public bool GuardPhysgun { get; private set; }
	public bool GuardToolgun { get; private set; }
	public bool GuardCarry { get; private set; }
	public bool GuardDamage { get; private set; }
	public long CleanupSeconds { get; private set; }
	public string AfterLeave { get; private set; } = AfterLeaveRemove;
	public int AwakeLimit { get; private set; }
	public float MaxSpeed { get; private set; }
	public bool ProtectImpacts { get; private set; }
	public string PropKillMode { get; private set; } = PropKillOff;
	public bool GhostHeld { get; private set; }
	public float PropKillWindow { get; private set; }
	public bool GhostSpawns { get; private set; }
	public bool BuddiesOn { get; private set; }
	public string BuddyShare { get; private set; } = "all";
	public bool CheckOverlap { get; private set; }
	/// <summary>What happens to the props behind sustained lag: freeze or remove. Only with a limit above zero.</summary>
	public string Relief { get; private set; } = ReliefFreeze;
	public int ReliefLimit { get; private set; }
	bool _shared;

	static double Bound( SBValue arg, int max )
	{
		var value = SuperuserArgumentParser.ReadNumber( arg.Text );
		if ( !(value >= 0 && value <= max) ) throw new Exception( "Expected a value from 0 to " + max + "." );
		return value;
	}

	// A second subscriber cannot undo an existing guard, widen a buddy grant, or raise a cap.
	public void Apply( string name, List<SBValue> args )
	{
		var key = args[0].Text;
		switch ( name )
		{
			case "ownership.guard":
				if ( key == "physgun" ) GuardPhysgun = true;
				else if ( key == "tool" ) GuardToolgun = true;
				else if ( key == "use" ) GuardCarry = true;
				else if ( key == "damage" ) GuardDamage = true;
				else throw new Exception( "Unknown ownership action." );
				break;
			case "ownership.share":
				if ( key != "all" && key != "physgun" && key != "tool" && key != "use" ) throw new Exception( "Unknown buddy scope." );
				if ( !_shared ) BuddiesOn = true;
				_shared = true;
				if ( BuddyShare == "all" ) BuddyShare = key;
				else if ( key != "all" && key != BuddyShare ) BuddiesOn = false;
				break;
			case "ownership.expire":
				var seconds = (int)Bound( args[0], 86400 );
				var action = args[1].Text;
				if ( action != AfterLeaveRemove && action != AfterLeaveUnlock ) throw new Exception( "Use remove or unlock." );
				if ( seconds > 0 && (CleanupSeconds == 0 || seconds < CleanupSeconds) )
				{
					CleanupSeconds = seconds;
					AfterLeave = action;
				}
				break;
			case "performance.relieve":
				if ( key != ReliefFreeze && key != ReliefRemove ) throw new Exception( "Use freeze or remove." );
				var most = (int)Bound( args[1], 256 );
				if ( most == 0 ) break;
				// Two subscribers: the gentler action and the lower limit
				if ( ReliefLimit == 0 || key == ReliefFreeze ) Relief = key;
				ReliefLimit = ReliefLimit == 0 ? most : Math.Min( ReliefLimit, most );
				break;
			case "physics.watch":
				if ( key == "overlap" ) CheckOverlap = true;
				else if ( key == "transfer" ) ProtectImpacts = true;
				else if ( key == "impact" )
				{
					if ( PropKillMode == PropKillOff ) PropKillMode = PropKillNoDamage;
				}
				else throw new Exception( "Unknown physics signal." );
				break;
			case "physics.ghost":
				if ( key == "spawn" ) GhostSpawns = true;
				else if ( key == "held" ) GhostHeld = true;
				else if ( key == "thrown" ) PropKillMode = PropKillPassThrough;
				else throw new Exception( "Unknown ghost phase." );
				break;
			case "physics.window":
				PropKillWindow = Math.Max( PropKillWindow, (float)Bound( args[0], 60 ) );
				break;
			case "physics.limit":
				if ( key == "speed" )
				{
					var speed = (float)Bound( args[1], 50000 );
					if ( speed > 0 && (MaxSpeed == 0 || speed < MaxSpeed) ) MaxSpeed = speed;
				}
				else if ( key == "awake" )
				{
					var awake = (int)Bound( args[1], 4096 );
					if ( awake > 0 && (AwakeLimit == 0 || awake < AwakeLimit) ) AwakeLimit = awake;
				}
				else throw new Exception( "Unknown physics limit." );
				break;
			default: throw new Exception( "Unknown physics subscription." );
		}
	}
}
