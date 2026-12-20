/// <summary>
/// An area's rules, one of each kind at most (<see cref="SuperuserAreaRule.Kinds"/>), kept even while off so their
/// settings survive switching them on again. A new area has none, so it restricts nothing. Kinds are also numbered
/// (Entry … Notify) for the per-frame checks, which never look a rule up by name.
/// </summary>
public sealed class SuperuserAreaRules
{
	public const int Entry = 0;
	public const int Safe = 1;
	public const int Damage = 2;
	public const int Props = 3;
	public const int Tools = 4;
	public const int Grabbing = 5;
	public const int Weapons = 6;
	public const int Noclip = 7;
	public const int Vehicles = 8;
	public const int Notify = 9;
	public const int Count = 10;

	SuperuserAreaRule[] _rules = new SuperuserAreaRule[Count];

	/// <summary>The number of a kind (Entry …), or -1.</summary>
	public static int Number( string kind )
	{
		var names = SuperuserAreaRule.Kinds.Split( ',' );
		for ( var i = 0; i < names.Length && i < Count; i++ )
			if ( names[i] == kind ) return i;
		return -1;
	}

	public static string Name( int kind ) => kind < 0 || kind >= Count ? "" : SuperuserAreaRule.Kinds.Split( ',' )[kind];

	/// <summary>The rule of this kind while it is on, else null. The per-frame form.</summary>
	public SuperuserAreaRule Active( int kind )
	{
		if ( kind < 0 || kind >= Count ) return null;
		var rule = _rules[kind];
		return rule is not null && rule.On ? rule : null;
	}

	/// <summary>The rule of this kind, made (off) when the area has none yet.</summary>
	public SuperuserAreaRule Get( string kind )
	{
		var number = Number( kind );
		if ( number < 0 ) throw new Exception( "There is no rule called " + kind + "." );
		if ( _rules[number] is null ) _rules[number] = new SuperuserAreaRule( kind );
		return _rules[number];
	}

	/// <summary>The rule of this kind, or null when the area has none (on or off).</summary>
	public SuperuserAreaRule Find( int kind ) => kind < 0 || kind >= Count ? null : _rules[kind];

	/// <summary>Whether any rule is on.</summary>
	public bool Any()
	{
		for ( var i = 0; i < Count; i++ )
			if ( Active( i ) is not null ) return true;
		return false;
	}

	/// <summary>Every rule of <paramref name="other"/>, copied (rules it lacks are removed here).</summary>
	public void CopyFrom( SuperuserAreaRules other )
	{
		for ( var i = 0; i < Count; i++ )
		{
			var source = other.Find( i );
			if ( source is null )
			{
				_rules[i] = null;
				continue;
			}
			var copy = new SuperuserAreaRule( source.Kind );
			copy.CopyFrom( source );
			_rules[i] = copy;
		}
	}

	/// <summary>What the area does, in a few words for lists ("Safe zone, no entry"); "" when nothing is on.</summary>
	public string Summary()
	{
		var words = new List<string>();
		for ( var i = 0; i < Count; i++ )
		{
			var rule = Active( i );
			if ( rule is not null ) words.Add( Word( rule ) );
		}
		return string.Join( ", ", words );
	}

	static string Word( SuperuserAreaRule rule )
	{
		var kind = rule.Kind;
		if ( kind == "entry" ) return "No entry";
		if ( kind == "safe" ) return rule.Mode == "all" ? "No damage" : "No PvP";
		if ( kind == "damage" ) return rule.Amount + " damage/s";
		if ( kind == "props" ) return rule.Clear && rule.ListMode == "all" ? "Prop-free" : "Props limited";
		if ( kind == "tools" ) return "Tools limited";
		if ( kind == "physgun" ) return "No physgun";
		if ( kind == "weapons" ) return "Weapons limited";
		if ( kind == "noclip" ) return "No noclip";
		if ( kind == "vehicles" ) return "No vehicles";
		return "Welcome title";
	}

	public JsonObject Write()
	{
		var json = new JsonObject();
		for ( var i = 0; i < Count; i++ )
		{
			var rule = _rules[i];
			if ( rule is not null ) json[rule.Kind] = rule.Write();
		}
		return json;
	}

	/// <summary>Saved rules. Throws in plain words when one is damaged or unknown.</summary>
	public static SuperuserAreaRules Read( JsonObject json )
	{
		var rules = new SuperuserAreaRules();
		if ( json is null ) return rules;
		if ( json.Count > Count ) throw new Exception( "area: too many rules." );
		var found = 0;
		for ( var i = 0; i < Count; i++ )
		{
			var kind = Name( i );
			if ( json[kind] is null ) continue;
			rules._rules[i] = SuperuserAreaRule.Read( kind, SuperuserJson.Object( json, kind, "area rules" ) );
			found++;
		}
		if ( found != json.Count ) throw new Exception( "area: unknown rule." );
		return rules;
	}
}
