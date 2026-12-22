/// <summary>Undo restores a selection, not just its pixels. Drafts derived from the live settings
/// remember their base so an older undo entry can pick up later settings without losing edits.</summary>
public sealed class SBDesignStep
{
	public string Name;
	public SBDesign Value, Baseline, Seed;
	public bool RulesOnly;
	public int Epoch;
	HashSet<string> _overrides;

	public void Rename( string oldName, string newName )
	{
		if ( Name == oldName ) Name = newName;
		Value = Value.Rename( oldName, newName );
		Baseline = Baseline.Rename( oldName, newName );
		if ( Seed is not null ) Seed = Seed.Rename( oldName, newName );
	}

	public SBDesignStep Edit( SBDesign next )
	{
		var step = new SBDesignStep { Name = Name, Value = next, Baseline = Baseline, Seed = Seed, RulesOnly = RulesOnly, Epoch = Epoch };
		if ( _overrides is not null )
		{
			// If the editor explicitly returns to today's baseline, resume following that setting.
			foreach ( var key in _overrides )
			{
				if ( !Different( Value, next, key ) )
				{
					step._overrides ??= new HashSet<string>();
					step._overrides.Add( key );
				}
			}
		}
		return step;
	}

	static bool Different( SBDesign a, SBDesign b, string key )
	{
		return a.Values.ContainsKey( key ) != b.Values.ContainsKey( key ) || a.Get( key ) != b.Get( key );
	}

	public void Rebase( SBDesign seed )
	{
		if ( Seed is null || seed == Seed ) return;
		var baseline = RulesOnly ? Seed.WithBehaviour( seed ) : seed;
		var next = baseline.Copy();
		var changed = new HashSet<string>();
		if ( _overrides is not null ) foreach ( var key in _overrides ) changed.Add( key );
		foreach ( var key in Value.Values.Keys ) if ( Different( Value, Seed, key ) ) changed.Add( key );
		foreach ( var key in Seed.Values.Keys ) if ( !Value.Values.ContainsKey( key ) ) changed.Add( key );
		HashSet<string> matching = null;
		foreach ( var key in changed )
		{
			if ( Value.Values.ContainsKey( key ) ) next.Values[key] = Value.Values[key];
			else next.Values.Remove( key );
			// Preserve overrides even when an intermediate settings update happens to match them.
			if ( !Different( next, baseline, key ) )
			{
				matching ??= new HashSet<string>();
				matching.Add( key );
			}
		}
		next.Validate();
		// Saving a copy changes the cleanliness baseline, not the underlying live settings.
		if ( Baseline == Seed ) Baseline = baseline;
		Seed = baseline;
		Value = next;
		_overrides = matching;
	}
}
