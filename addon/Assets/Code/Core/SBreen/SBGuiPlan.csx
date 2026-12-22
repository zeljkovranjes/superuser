/// <summary>Immutable after construction. No subject, authority or input data is retained by a shared plan.</summary>
public sealed class SBGuiPlan
{
	public SBGuiSurface Surface;
	public SBDesign Design;
	public SBGuiTree Tree;
	public SBFollowOptions Follow;
	public List<string> Keys = new List<string>();
	public List<SBGuiLink> Links = new List<SBGuiLink>();
	public List<SBGuiRoute> Routes = new List<SBGuiRoute>();
	public int Distance = -1, Aimed = -1, Clear = -1;
	public bool Ready;
	public string Error;
	public int Side;
	public float Extent;
	SBGuiRun _builder;

	public bool Build( SBGuiRun caller, long deadline )
	{
		_builder ??= new SBGuiRun( caller.Program, Surface, new SBGuiState(), null ) { Designs = caller.Designs, Building = this };
		var before = _builder.TotalSteps;
		var vm = _builder;
		try { Ready = vm.Slice( deadline ); }
		catch ( Exception ) { _builder = null; throw; }
		finally
		{
			caller.Steps = vm.TotalSteps - before;
			caller.TotalSteps += caller.Steps;
		}
		if ( !Ready ) return false;
		Tree = _builder.Tree;
		Follow = _builder.Follow;
		_builder = null;
		return true;
	}

	public int Slot( string key )
	{
		var at = Keys.IndexOf( key );
		if ( at >= 0 ) return at;
		// A user-edited text template can introduce arbitrary keys. Overflow reads as unavailable.
		if ( Keys.Count >= 96 || key.Length > 129 || key.Length == 0 )
		{
			at = Keys.IndexOf( "" );
			if ( at >= 0 ) return at;
			key = "";
		}
		at = Keys.Count;
		Keys.Add( key );
		if ( key == "distance" ) Distance = at;
		else if ( key == "aimed" ) Aimed = at;
		else if ( key == "clear" ) Clear = at;
		return at;
	}

	public void Link( SBGuiTree tree, string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		var node = tree.Last();
		var index = tree.Ordered.Count - 1;
		var item = Links.Count == 0 ? null : Links[Links.Count - 1];
		if ( item is null || item.Index != index )
		{
			item = new SBGuiLink { Index = index };
			Links.Add( item );
		}
		item.Declare( this, node, name, args, named );
	}

	public void Route( List<SBValue> args )
	{
		if ( Routes.Count >= 32 ) throw new Exception( "Use at most 32 template routes." );
		var route = new SBGuiRoute
		{
			Slot = Slot( args[0].Text ), Match = args[1].Text, Design = args[2].Text,
			Priority = args.Count > 3 ? SuperuserArgumentParser.ReadInteger( args[3].Text ) : 0,
			List = args.Count > 4 && args[4].Text == "true"
		};
		if ( route.Match == "" || route.Design == "" || route.List && route.Match.Contains( ',' ) ) return;
		Routes.Add( route );
	}

	public SBDesign Select( SBGuiSlots slots, SBDesignSession session )
	{
		var best = -1;
		SBGuiRoute chosen = null;
		for ( var i = 0; i < Routes.Count; i++ )
		{
			var route = Routes[i];
			if ( chosen is not null && route.Priority < chosen.Priority ) continue;
			var at = route.Position( slots.Values[route.Slot].Text );
			if ( at < 0 || chosen is not null && route.Priority == chosen.Priority && at >= best ) continue;
			chosen = route;
			best = at;
		}
		return chosen is null ? Design : session.Find( chosen.Design, false );
	}
}
