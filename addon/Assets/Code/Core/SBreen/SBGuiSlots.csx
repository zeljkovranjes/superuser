/// <summary>A slot references the current lease's cell. A packet mutates that cell once, not once per node.</summary>
public sealed class SBGuiSlots
{
	public SBGuiPlan Plan;
	public SBPublicCell[] Values;
	int[] _versions;
	public bool[] Changed;
	bool _missing;
	int _distance = -1;
	bool _aimed, _clear, _traced;
	public bool Flipped;
	public bool Turned;
	public bool Fresh = true;
	public bool TracksProjection => Plan.Side != 0 || Plan.Distance >= 0 || Plan.Aimed >= 0 || Plan.Clear >= 0;

	public SBGuiSlots( SBGuiRun run, SBGuiPlan plan )
	{
		Plan = plan;
		var count = plan.Keys.Count;
		Values = new SBPublicCell[count];
		_versions = new int[count];
		Changed = new bool[count];
		for ( int i = 0; i < count; i++ )
		{
			if ( plan.Keys[i] == "" ) Values[i] = new SBPublicCell();
			else if ( run.Workbench || i == plan.Distance || i == plan.Aimed || i == plan.Clear )
			{
				Values[i] = new SBPublicCell();
				if ( run.Workbench ) Values[i].Set( SBGuiBinding.Value( run, plan.Keys[i] ) );
			}
			else Values[i] = run.Input( plan.Keys[i] );
			if ( Values[i] is null ) _missing = true;
		}
	}

	bool Mirror( SBFollowProjection p ) => Plan.Side > 0 ? p.X > p.Width / 2 && p.X + Plan.Extent * p.Scale > p.Width
		: Plan.Side < 0 && p.X < p.Width / 2 && p.X < Plan.Extent * p.Scale;

	public bool Moved( SBFollowProjection p ) => p is not null && (Plan.Side != 0 && Flipped != Mirror( p )
		|| Plan.Distance >= 0 && _distance != (int)MathF.Round( p.Distance ) || Plan.Aimed >= 0 && _aimed != p.Aimed
		|| Plan.Clear >= 0 && (_traced != p.Traced || _clear != p.Clear));

	public bool Refresh( SBGuiRun run )
	{
		var p = run.Projected;
		Turned = false;
		if ( p is not null )
		{
			if ( Plan.Side != 0 && Mirror( p ) != Flipped ) { Flipped = !Flipped; Turned = true; }
			if ( Plan.Distance >= 0 && _distance != (int)MathF.Round( p.Distance ) )
			{
				_distance = (int)MathF.Round( p.Distance );
				Values[Plan.Distance].Set( _distance.ToString() );
			}
			if ( Plan.Aimed >= 0 && (Fresh || _aimed != p.Aimed) )
			{
				_aimed = p.Aimed;
				Values[Plan.Aimed].Set( _aimed ? "true" : "false" );
			}
			if ( Plan.Clear >= 0 && (Fresh || _traced != p.Traced || _clear != p.Clear) )
			{
				_traced = p.Traced;
				_clear = p.Clear;
				Values[Plan.Clear].Set( !_traced ? null : _clear ? "true" : "false" );
			}
		}
		var dirty = Fresh || Turned;
		var retry = _missing;
		_missing = false;
		for ( int i = 0; i < Values.Length; i++ )
		{
			var value = Values[i];
			if ( retry && value == Empty ) value = null;
			if ( value is null )
			{
				if ( !Fresh ) value = run.Input( Plan.Keys[i] );
				if ( value is null ) { _missing = true; value = Empty; }
				else _versions[i] = value.Revision - 1;
				Values[i] = value;
			}
			Changed[i] = Fresh || _versions[i] != value.Revision;
			if ( !Changed[i] ) continue;
			_versions[i] = value.Revision;
			dirty = true;
		}
		return dirty;
	}

	static readonly SBPublicCell Empty = new SBPublicCell();
}
