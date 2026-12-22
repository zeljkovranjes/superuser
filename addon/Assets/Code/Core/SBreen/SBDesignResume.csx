/// <summary>Keep only the local selection, not the old app, callbacks, roster or private library.</summary>
public sealed class SBDesignResume
{
	public SBDesignStep Step;
	public int Revision;
	public bool Conflict;
	public string Recovery, Export;
	public bool Changed;

	SBDesign Migrate( SBDesign old, SBDesignSchema schema )
	{
		var next = new SBDesign( schema );
		foreach ( var key in old.Values.Keys )
		{
			var value = schema.Fields.ContainsKey( key ) ? schema.Fields[key].Check( old.Values[key], true ) : null;
			if ( value is not null ) next.Values.Add( key, value );
		}
		return next;
	}

	public SBDesignStep Restore( SBDesignSchema schema, int epoch, SBDesign settings )
	{
		var value = Migrate( Step.Value, schema );
		Changed = !value.Same( Step.Value );
		if ( value.Values.Count == 0 && Step.Value.Values.Count > 0 ) throw new Exception( "No matching fields." );
		var baseline = Migrate( Step.Baseline, schema );
		var next = new SBDesignStep { Value = value, Name = Step.Name, Baseline = baseline, RulesOnly = Step.RulesOnly, Epoch = epoch };
		if ( settings is not null && Step.Seed is not null )
		{
			next.Seed = Step.Baseline == Step.Seed ? baseline : Migrate( Step.Seed, schema );
			next.Rebase( settings );
		}
		next.Value.Validate();
		return next;
	}
}
