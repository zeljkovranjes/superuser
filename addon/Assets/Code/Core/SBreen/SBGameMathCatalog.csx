/// <summary>Pure scalar helpers. Times are supplied by the caller; no clock, timer or game state is accessed.</summary>
public static class SBGameMathCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 4, "math.remap", "value:number fromStart:number fromEnd:number toStart:number toEnd:number", "number", "Map between directed ranges, extrapolating outside them. The input range cannot be empty." );
		SBCatalog.Pure( 4, "math.approach", "current:number target:number maxStep:number", "number", "Move toward target by at most a non-negative step, without overshooting." );
		SBCatalog.Pure( 4, "math.damp", "current:number target:number halfLife:number seconds:number", "number", "Exponential smoothing. Each positive half-life in seconds halves the remaining distance." );
		SBCatalog.Pure( 4, "math.spring", "current:number target:number velocity:number hertz:number seconds:number component?:string", "number", "Critically damped spring at positive Hz. Request position (default) and velocity with the same initial state before updating either." );
		SBCatalog.Pure( 4, "math.ease", "t:number curve:string direction:string", "number", "Clamp t to 0..1. Curve: quad, cubic, quart, quint, sine, circ, expo, back, elastic or bounce. Direction: in, out or inOut. Back and elastic can overshoot." );

		SBCatalog.Pure( 4, "ease.bezier", "t:number x1:number y1:number x2:number y2:number", "number", "Cubic timing curve from (0,0) to (1,1). Solve for y at clamped time t; both x controls must be in 0..1. Allows overshoot." );
		SBCatalog.Pure( 4, "ease.hermite", "t:number start:number end:number startSlope:number endSlope:number", "number", "Cubic interpolation at clamped t with endpoint slopes measured per unit of normalized time." );
		SBCatalog.Pure( 4, "ease.catmullRom", "t:number previous:number start:number end:number next:number", "number", "Uniform Catmull-Rom between the middle two keys. Clamp t to 0..1; overshoot is possible." );
		SBCatalog.Pure( 4, "ease.steps", "t:number steps:int", "number", "Hold at each of a positive number of equal steps; return 0 before the start and 1 at or after the end." );
		SBCatalog.Pure( 4, "ease.fade", "elapsed:number attack:number hold:number release:number", "number", "Linear 0..1 fade in, hold and fade out in seconds. Zero lengths skip phases; outside the envelope return 0." );
		SBCatalog.Pure( 4, "ease.pingPong", "elapsed:number leg:number", "number", "Loop 0 to 1 and back, taking a positive leg duration in each direction. Negative time runs backward." );
		SBCatalog.Pure( 4, "ease.smootherstep", "t:number", "number", "Quintic blend with zero speed and acceleration at both ends. Clamp t to 0..1." );
		SBCatalog.Pure( 4, "ease.bias", "t:number midpoint:number", "number", "Schlick bias on clamped t; map 0.5 to the requested midpoint strictly between 0 and 1." );
		SBCatalog.Pure( 4, "ease.shake", "seconds:number hertz:number halfLife:number", "number", "Signed unit sine offset starting at zero. Frequency and amplitude half-life in seconds must be positive." );
		SBCatalog.Pure( 4, "ease.stagger", "elapsed:number index:int spacing:number duration:number", "number", "Clamped 0..1 progress of a zero-based item, starting at index times spacing. Duration must be positive." );

		SBCatalog.Pure( 4, "balance.armorDamage", "damage:number armor:number halfArmor:number", "number", "Damage through non-negative armor. At positive halfArmor, incoming damage is halved." );
		SBCatalog.Pure( 4, "balance.effectiveHealth", "health:number armor:number halfArmor:number", "number", "Raw damage needed to defeat non-negative armor, using the same positive halfArmor as armorDamage." );
		SBCatalog.Pure( 4, "balance.resistance", "first:number second:number", "number", "Stack two independent damage reductions, each 0..1, by multiplying their remaining fractions." );
		SBCatalog.Pure( 4, "balance.shieldLeak", "damage:number shield:number bypass:number", "number", "Health damage after a 0..1 fraction bypasses the shield and the shield absorbs as much of the rest as possible." );
		SBCatalog.Pure( 4, "balance.criticalDamage", "damage:number chance:number multiplier:number", "number", "Expected damage per hit with a 0..1 critical chance and non-negative total crit multiplier." );
		SBCatalog.Pure( 4, "balance.hitsToKill", "health:number damage:number", "int", "Whole hits needed at positive damage per hit. Zero health requires no hits." );
		SBCatalog.Pure( 4, "balance.timeToKill", "health:number damage:number rpm:number magazine:int reload:number", "number", "Seconds to kill, first hit instant. Positive damage, RPM and magazine size; add reload seconds between magazines." );
		SBCatalog.Pure( 4, "balance.sustainedDps", "damage:number rpm:number magazine:int reload:number", "number", "Long-run damage per second at positive RPM and magazine size. Reload adds to the normal shot interval." );
		SBCatalog.Pure( 4, "balance.falloff", "distance:number near:number far:number minimum:number", "number", "Range multiplier: 1 through near, then linear down to minimum (0..1) at far and beyond. Require near below far." );
		SBCatalog.Pure( 4, "balance.splash", "damage:number distance:number radius:number exponent:number", "number", "Explosion damage scaled by remaining radius fraction to a positive exponent. Zero at or outside a positive radius." );
		SBCatalog.Pure( 4, "balance.reloadAmount", "loaded:int capacity:int reserve:int", "int", "Rounds to transfer from reserve to fill a magazine. Full or overfull magazines take zero." );
		SBCatalog.Pure( 4, "balance.burstDuration", "shots:int burstSize:int rpm:number gap:number", "number", "Seconds from first to last shot. A burst gap replaces one shot interval; burst size and RPM must be positive." );
		SBCatalog.Pure( 4, "balance.regen", "current:number capacity:number rate:number elapsed:number delay:number", "number", "Clamp to 0..capacity, then regenerate or drain at a signed rate per second only after the delay. Never overfill or go below zero." );
		SBCatalog.Pure( 4, "balance.cooldown", "baseSeconds:number haste:number", "number", "Cooldown after non-negative haste points. Each 100 points adds one base cast rate, so 100 halves the duration." );
		SBCatalog.Pure( 4, "balance.charges", "current:int capacity:int elapsedMs:int periodMs:int", "int", "Available charges after one recharge per complete positive period in milliseconds, capped at capacity." );
		SBCatalog.Pure( 4, "balance.pulses", "previousMs:int elapsedMs:int periodMs:int", "int", "Count repeating effects due in (previous, elapsed] since start, in milliseconds. Positive period, no tick at zero or backward time." );
		SBCatalog.Pure( 4, "balance.shotsBeforeOverheat", "heat:int limit:int gain:int cooling:int", "int", "Shots through the first one reaching the heat limit. Positive heat gain per shot, cooling between shots; 0 if hot, -1 if sustainable." );
		SBCatalog.Pure( 4, "balance.lifesteal", "damage:number victimHealth:number fraction:number missingHealth:number", "number", "Heal a 0..1 share of dealt damage, excluding overkill and capped by missing health." );
		SBCatalog.Pure( 4, "balance.captureTime", "attackers:int defenders:int soloSeconds:number extraRate:number", "number", "Seconds to capture after canceling opposing players one-for-one. Each extra attacker adds a fraction of solo rate. Return -1 when stalled." );
		SBCatalog.Pure( 4, "balance.respawnWait", "elapsedMs:int minimumMs:int waveMs:int", "int", "Wait from death to the first wave at or after the minimum delay. Elapsed is round time at death; waves start at 0 with positive spacing." );

		SBCatalog.Pure( 4, "progression.xpForLevel", "level:int first:int step:int", "int", "Cumulative XP for a one-based level. Level 1 starts at zero, level 2 costs positive first XP, each later level costs step more." );
		SBCatalog.Pure( 4, "progression.levelForXp", "xp:int first:int step:int", "int", "Highest level reached on the xpForLevel curve, starting at level 1. The first cost must be positive." );
		SBCatalog.Pure( 4, "progression.levelProgress", "xp:int first:int step:int", "number", "Fraction of the way to the next level on the xpForLevel curve. Exactly 0 on a threshold." );
		SBCatalog.Pure( 4, "progression.xpAward", "baseXp:number level:int enemyLevel:int halfGap:number", "number", "XP after an overlevel penalty. Each positive halfGap levels above the enemy halves XP; stronger enemies award full XP." );
		SBCatalog.Pure( 4, "progression.restedXp", "baseXp:number pool:number bonus:number", "number", "Total XP with rested bonus. Add base XP times the bonus fraction, spending at most the available bonus XP pool." );
		SBCatalog.Pure( 4, "progression.prestige", "lifetime:number threshold:number exponent:number", "int", "Total prestige earned, not yet-claimable delta: floor of lifetime divided by threshold, raised to exponent before rounding. Both parameters positive." );
		SBCatalog.Pure( 4, "progression.softCap", "value:number knee:number headroom:number", "number", "Keep values through the knee, then taper toward knee plus positive headroom. One headroom of excess earns half of it." );
		SBCatalog.Pure( 4, "progression.streak", "points:number streak:int extra:number maxBonus:number", "number", "Points for this hit in a one-based streak. Each extra hit adds a fraction of base points, capped by maxBonus as a fraction." );
		SBCatalog.Pure( 4, "progression.upgradeCost", "first:int growthBps:int count:int", "int", "Total price of 0..32 upgrades from a positive first price. Raise each next price by 0..10000 basis points, rounding up each step." );
		SBCatalog.Pure( 4, "progression.affordable", "budget:int first:int growthBps:int limit:int", "int", "Most upgrades affordable up to a limit of 0..32, using upgradeCost pricing. Exact budget counts." );
		SBCatalog.Pure( 4, "progression.discount", "price:int discountBps:int", "int", "Integer price after a 0..10000 basis point discount. Round the customer's savings down to whole currency." );
		SBCatalog.Pure( 4, "progression.splitReward", "pool:int members:int index:int", "int", "Equal whole shares with leftover coins going to the first members. Index is zero-based and must name a member." );
		SBCatalog.Pure( 4, "progression.bundleCost", "quantity:int unitPrice:int bundleSize:int bundlePrice:int", "int", "Cheapest cost to buy at least quantity, mixing singles and positive-size packs. Allows an extra pack when cheaper." );
		SBCatalog.Pure( 4, "progression.stackSpace", "emptySlots:int stackSize:int partialCount:int", "int", "Free inventory space in empty slots plus one partial stack. Positive stack size; pass 0 if there is no partial stack." );
		SBCatalog.Pure( 4, "progression.pityChance", "baseChance:number misses:int softLimit:int guarantee:int", "number", "Next drop chance. Hold base (0..1) through softLimit misses, then rise linearly to certainty at guarantee misses; guarantee must be later." );
		SBCatalog.Pure( 4, "progression.waveBudget", "basePoints:number wave:int growth:number players:int extraRate:number", "number", "Spawn points for one-based waves and positive party size. Compound growth fraction per wave, then add extraRate fraction per extra player." );

		SBCatalog.Pure( 4, "motion_math.position", "start:number velocity:number acceleration:number seconds:number", "number", "Position after non-negative seconds under constant signed acceleration. Includes the starting offset." );
		SBCatalog.Pure( 4, "motion_math.velocity", "initial:number acceleration:number seconds:number", "number", "Signed velocity under constant acceleration after non-negative seconds, allowing reversals." );
		SBCatalog.Pure( 4, "motion_math.arrivalTime", "distance:number speed:number acceleration:number", "number", "First time to cover a non-negative distance from non-negative speed with signed acceleration. Return -1 if unreachable." );
		SBCatalog.Pure( 4, "motion_math.stoppingDistance", "speed:number braking:number reaction:number", "number", "Coast during reaction seconds, then brake to rest at a positive deceleration. Use non-negative speed." );
		SBCatalog.Pure( 4, "motion_math.speedLimit", "distance:number braking:number endSpeed:number", "number", "Maximum speed now to reach a non-negative end speed over the remaining distance at positive braking strength." );
		SBCatalog.Pure( 4, "motion_math.travelTime", "distance:number maxSpeed:number acceleration:number braking:number", "number", "Fastest rest-to-rest time with positive speed cap, acceleration and braking. Short runs may never reach the cap." );
		SBCatalog.Pure( 4, "motion_math.jumpSpeed", "height:number gravity:number", "number", "Upward launch speed for a non-negative apex height. Supply positive downward gravity magnitude." );
		SBCatalog.Pure( 4, "motion_math.jumpGravity", "height:number apexSeconds:number", "number", "Required downward gravity magnitude for a jump of positive height with a positive time to its peak." );
		SBCatalog.Pure( 4, "motion_math.landingTime", "verticalSpeed:number height:number gravity:number", "number", "Seconds to land from non-negative height above ground, up positive. Positive downward gravity; an upward launch at ground returns flight time." );
		SBCatalog.Pure( 4, "motion_math.apexHeight", "verticalSpeed:number gravity:number", "number", "Remaining climb under positive downward gravity. A falling object has zero climb left." );
		SBCatalog.Pure( 4, "motion_math.throwSpeed", "rise:number seconds:number gravity:number", "number", "Signed vertical launch speed to hit a relative elevation after positive seconds. Gravity is a positive downward magnitude." );
		SBCatalog.Pure( 4, "motion_math.projectileDrop", "range:number horizontalSpeed:number gravity:number", "number", "Drop below a straight trajectory at range, ignoring drag. Horizontal speed and downward gravity must be positive." );
		SBCatalog.Pure( 4, "motion_math.minLaunchSpeed", "range:number rise:number gravity:number", "number", "Minimum launch speed to reach a horizontal range and signed rise under positive downward gravity, ignoring drag." );
		SBCatalog.Pure( 4, "motion_math.interceptTime", "gap:number speed:number targetSpeed:number", "number", "Seconds to catch a target ahead moving at signed speed along the same line. Return -1 if it cannot be caught." );
		SBCatalog.Pure( 4, "motion_math.rebound", "velocity:number surfaceVelocity:number restitution:number", "number", "Signed velocity after bouncing off a moving surface. Restitution 0 sticks, 1 is elastic." );
		SBCatalog.Pure( 4, "motion_math.collisionVelocity", "velocity:number mass:number otherVelocity:number otherMass:number restitution:number", "number", "First body's velocity after a one-dimensional collision. Both masses positive; restitution in 0..1." );
		SBCatalog.Pure( 4, "motion_math.dragSpeed", "velocity:number drag:number seconds:number", "number", "Signed velocity under quadratic drag alone. Non-negative drag coefficient per distance and elapsed seconds." );
		SBCatalog.Pure( 4, "motion_math.terminalSpeed", "gravity:number drag:number", "number", "Terminal fall speed under positive downward gravity and positive quadratic drag per distance." );

		SBCatalog.Pure( 4, "units.length", "value:number from:string to:string", "number", "Convert signed distance: u (one inch), ft, yd, mi, mm, cm, m or km. Unit codes are case-sensitive." );
		SBCatalog.Pure( 4, "units.area", "value:number from:string to:string", "number", "Convert non-negative area: u2, ft2, yd2, cm2, m2, km2, ha or acre. A square game unit is a square inch." );
		SBCatalog.Pure( 4, "units.volume", "value:number from:string to:string", "number", "Convert non-negative volume: u3, ft3, cm3, m3, L or USgal. A cubic game unit is a cubic inch." );
		SBCatalog.Pure( 4, "units.speed", "value:number from:string to:string", "number", "Convert signed speed: u/s, ft/s, m/s, km/h, mph or kt. One game unit is one inch." );
		SBCatalog.Pure( 4, "units.mass", "value:number from:string to:string", "number", "Convert non-negative mass: g, kg, t (metric tonnes), oz or lb." );
		SBCatalog.Pure( 4, "units.acceleration", "value:number from:string to:string", "number", "Convert signed acceleration: u/s2, ft/s2, m/s2 or g (standard Earth gravity)." );
		SBCatalog.Pure( 4, "units.force", "value:number from:string to:string", "number", "Convert signed force: kg*u/s2, N, kN or lbf. Game units are inches." );
		SBCatalog.Pure( 4, "units.energy", "value:number from:string to:string", "number", "Convert energy or work: kg*u2/s2, J, kJ, Wh, kWh or ft*lbf. Game units are inches." );
		SBCatalog.Pure( 4, "units.soundDelay", "distance:number celsius:number", "number", "Approximate sound travel seconds in air over game units at -50..50 C. Uses 331.3 + 0.606 times Celsius in m/s." );
		SBCatalog.Pure( 4, "units.kineticEnergy", "kg:number speed:number", "number", "Kinetic energy in joules from non-negative mass in kg and signed game units per second." );
		SBCatalog.Pure( 4, "units.wheelSpeed", "rpm:number radius:number", "number", "Signed ground speed in game units per second for a rolling wheel at signed RPM and positive radius in game units. No slip." );
	}
}
