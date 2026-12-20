/// <summary>Validated typed values for one installed weapon. Derived mechanics are independent of the native setters.</summary>
public sealed class SBWeaponPlan
{
	public SBWeaponSchema Schema;
	public Dictionary<string, object> Values = new Dictionary<string, object>();
	public Dictionary<string, float> Numbers = new Dictionary<string, float>();
	public string Mode = "";
	public bool Handling;
	public bool Contextual;
	public bool Custom;

	public bool Has( string id ) => Values.ContainsKey( id );
	public float Number( string id, float fallback ) => Numbers.ContainsKey( id ) ? Numbers[id] : fallback;

	float Effective( string id ) => Number( id, (float)SuperuserArgumentParser.ReadNumber( Schema.Fields[id].Info.Default ) );

	bool Reversed( string a, string b ) => (Has( a ) || Has( b )) && Schema.Fields.ContainsKey( a ) && Schema.Fields.ContainsKey( b ) && Effective( a ) > Effective( b );

	public string Prepare( SBWeaponSchema schema, Dictionary<string, string> changes )
	{
		Schema = schema;
		foreach ( var id in changes.Keys )
		{
			if ( !schema.Fields.ContainsKey( id ) ) return "Unknown weapon field: " + id;
			var field = schema.Fields[id];
			if ( field.Custom ) Custom = true;
			var text = changes[id];
			if ( !field.Info.Valid( text ) ) return "Invalid value for " + field.Info.Label + ".";
			Values.Add( id, field.Decode( text ) );
			if ( field.Info.Kind == "number" || field.Info.Kind == "integer" ) Numbers.Add( id, (float)SuperuserArgumentParser.ReadNumber( text ) );
		}
		if ( Has( "primary.mode" ) ) Mode = changes["primary.mode"];
		Handling = Mode != "" || Has( "handling.sprint" ) || Has( "movement.walk" ) || Has( "movement.aim" );
		Contextual = Has( "spread.moving" ) || Has( "spread.air" ) || Has( "spread.scope" ) || Has( "reload.empty" ) || Has( "reload.tactical" );
		if ( Reversed( "recoil.pitch.x", "recoil.pitch.y" ) || Reversed( "recoil.yaw.x", "recoil.yaw.y" ) ) return "Recoil minimum must not exceed its maximum.";
		if ( Reversed( "npc.minrange", "npc.maxrange" ) || Reversed( "npc.burstmin", "npc.burstmax" ) || Reversed( "npc.restmin", "npc.restmax" ) ) return "NPC minimum must not exceed its maximum.";
		if ( Reversed( "secondary.defaultclip", "secondary.clipsize" ) ) return "Starting rounds exceed the secondary magazine.";
		if ( Has( "falloff.start" ) || Has( "falloff.end" ) || Has( "falloff.minimum" ) )
		{
			if ( !schema.Fields.ContainsKey( "falloff.end" ) || !schema.Fields.ContainsKey( "falloff.minimum" ) || !schema.Fields.ContainsKey( "ballistics.damage" ) ) return "This weapon has no configurable falloff.";
			if ( Effective( "falloff.start" ) >= Effective( "falloff.end" ) ) return "Falloff must start before it ends.";
			if ( Has( "falloff.minimum" ) && Effective( "falloff.minimum" ) > Effective( "ballistics.damage" ) ) return "Minimum damage exceeds base damage.";
		}
		return "";
	}
}
