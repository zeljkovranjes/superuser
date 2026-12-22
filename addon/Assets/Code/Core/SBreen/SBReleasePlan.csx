/// <summary>Only the requested release is fixed. Try keeping each installed module before considering a
/// newer compatible release. The result is a complete dependency-first catalog, or no changes at all.</summary>
public sealed class SBReleasePlan
{
	public const int Limit = 24;
	public const string Folder = "superuser/private/sbreen/";

	public static string Path( string id, string hash )
	{
		if ( !SBCompiler.LegalId( id ) || !SBRegistryWire.Digest( hash ) ) throw new Exception( "Invalid release path." );
		return Folder + id + "-" + hash + ".json";
	}

	public static void Write( SuperuserStore store, string path, string text )
	{
		var problem = store.Write( path, text );
		if ( problem is not null || store.Read( path ) != text ) throw new Exception( problem ?? "Could not verify the release on disk." );
	}

	public static void Save( SuperuserStore store, SuperuserDocumentFile index, JsonArray rows, JsonObject owners, List<string> retiring )
	{
		var root = new JsonObject();
		root["installed"] = rows;
		root["publishers"] = owners;
		root["retired"] = JsonValue.Create( retiring.Count == 0 ? "" : retiring[0] );
		root["retiredSet"] = SuperuserJson.TextArray( retiring );
		var failed = index.Save( store, root );
		if ( failed is not null ) throw new Exception( failed );
	}

	public static bool Automatic( bool follows, bool registry, string installed, string failed, string candidate ) =>
		follows && registry && SBRegistryWire.Newer( candidate, installed ) && (failed == "" || SBRegistryWire.Newer( candidate, failed ));
	public Dictionary<string, SBProgram> Installed = new Dictionary<string, SBProgram>();
	public HashSet<string> Disabled = new HashSet<string>();
	public SBProgram Draft;
	public string DraftProblem()
	{
		if ( Draft is null || !Installed.ContainsKey( Draft.Id ) ) return "";
		var users = new List<string>();
		var lost = "";
		foreach ( var id in Ids( Installed ) )
		{
			var consumer = Installed[id];
			if ( !consumer.Needs.ContainsKey( Draft.Id ) ) continue;
			foreach ( var topic in consumer.Needs[Draft.Id] )
			{
				if ( Draft.Promises.Contains( topic ) || !Installed[Draft.Id].Promises.Contains( topic ) ) continue;
				if ( lost == "" ) lost = topic;
				users.Add( id );
				break;
			}
		}
		if ( users.Count == 0 ) return "";
		var names = string.Join( ", ", users );
		return lost + ": Used by " + names + ". Update " + names + " too, or keep it.";
	}
	public List<SBProgram> Result = new List<SBProgram>();
	public string Reason = "";
	Dictionary<string, List<SBProgram>> _options = new Dictionary<string, List<SBProgram>>();
	Dictionary<string, SBProgram> _chosen = new Dictionary<string, SBProgram>();
	List<string> _required = new List<string>();
	int _remaining;
	string _root;
	int _moves;
	int _best;
	public HashSet<string> Changing = new HashSet<string>();
	HashSet<string> _connected = new HashSet<string>();

	// A local or deliberately pinned copy has no alternatives unless it is the explicit target.
	public void Offer( SBProgram release )
	{
		var id = release.Id;
		if ( !SBRegistryWire.Version( release.Version ) ) throw new Exception( "Invalid version for " + id + "." );
		if ( Installed.ContainsKey( id ) && !SBRegistryWire.Newer( release.Version, Installed[id].Version ) ) return;
		if ( !_options.ContainsKey( id ) ) _options[id] = new List<SBProgram>();
		var list = _options[id];
		var i = 0;
		while ( i < list.Count && SBRegistryWire.Newer( list[i].Version, release.Version ) ) i++;
		if ( i < list.Count && list[i].Version == release.Version ) throw new Exception( "Conflicting listings for " + id + " " + release.Version + "." );
		list.Insert( i, release );
	}

	public static List<string> Ids( Dictionary<string, SBProgram> programs )
	{
		var ids = programs.Keys.ToList();
		ids.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		return ids;
	}

	public static string Needs( Dictionary<string, SBProgram> programs, string id, HashSet<string> disabled = null )
	{
		var names = new List<string>();
		foreach ( var key in Ids( programs ) )
			if ( key != id && (disabled is null || !disabled.Contains( key )) && programs[key].Requires.Split( ',' ).Contains( id ) ) names.Add( key );
		return names.Count == 0 ? "" : "Required by " + string.Join( ", ", names ) + (disabled is null ? ". Remove those modules first." : ". Turn those modules off first.");
	}

	// A single oversized registry closure must not stall every other subscription. The registry
	// walks new outgoing links; include installed reverse links too, so exact-pin pairs stay atomic.
	public List<string> Group( string root, SBProgram draft )
	{
		var wanted = new HashSet<string> { root };
		var queue = new List<string> { root };
		for ( int i = 0; i < queue.Count && i < Limit + 32; i++ )
		{
			var id = queue[i];
			var p = id == root && draft is not null ? draft : Installed.ContainsKey( id ) ? Installed[id] : null;
			if ( p is not null && p.Requires != "" ) foreach ( var dep in p.Requires.Split( ',' ) ) if ( wanted.Add( dep ) ) queue.Add( dep );
			foreach ( var other in Installed.Values )
				if ( !wanted.Contains( other.Id ) && other.Requires != "" && other.Requires.Split( ',' ).Contains( id ) && wanted.Add( other.Id ) ) queue.Add( other.Id );
		}
		queue.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		return queue;
	}

	public static bool Incomplete( JsonObject reply )
	{
		if ( reply["status"]?.ToString() == "413" ) return true;
		var missing = reply["incomplete"];
		if ( missing is JsonArray ids ) return ids.Count != 0;
		if ( missing is JsonObject modules ) return modules.Count != 0;
		return missing is not null && missing.ToString() != "false";
	}
	public bool Resolve( SBProgram target )
	{
		_remaining = 2048;
		return TryRelease( target );
	}

	// Offer() already discarded downgrades and sorted the available versions. A blocked
	// major upgrade must not hide a compatible patch, even on a truncated history page.
	public SBProgram Newest( string id )
	{
		_remaining = 2048;
		Result.Clear();
		Reason = "";
		if ( !_options.ContainsKey( id ) ) return null;
		var blocked = "";
		foreach ( var option in _options[id] )
		{
			if ( TryRelease( option ) ) return option;
			if ( blocked == "" ) blocked = option.Id + " " + option.Version + ": " + Reason;
			if ( _remaining <= 0 ) break;
		}
		Reason = blocked;
		return null;
	}

	bool TryRelease( SBProgram target )
	{
		Result.Clear();
		Reason = "";
		_chosen.Clear();
		_required = Ids( Installed );
		Required( target );
		_moves = 0;
		_best = Limit + 1;
		_root = target.Id;
		if ( Choose( target ) || Result.Count != 0 ) { Reason = ""; return true; }
		if ( _remaining <= 0 ) Reason = "Too many version combinations. Narrow the required versions.";
		return false;
	}

	// Never exhaust the search budget by permuting unrelated subscriptions. Try the immediate
	// providers and dependents first, preserving the rest of the installation as fixed constraints.
	void Required( SBProgram target )
	{
		_connected.Clear();
		_connected.Add( target.Id );
		var queue = new List<string> { target.Id };
		var order = new List<string> { target.Id };
		for ( int i = 0; i < queue.Count && i <= 256 + Limit; i++ )
		{
			var id = queue[i];
			if ( i > 0 && Installed.ContainsKey( id ) ) order.Add( id );
			if ( id == target.Id ) Dependencies( target, queue );
			else
			{
				if ( Installed.ContainsKey( id ) ) Dependencies( Installed[id], queue );
				if ( _options.ContainsKey( id ) ) foreach ( var option in _options[id] ) Dependencies( option, queue );
			}
			foreach ( var key in _required )
			{
				if ( _connected.Contains( key ) || Installed[key].Requires == "" || !Installed[key].Requires.Split( ',' ).Contains( id ) ) continue;
				_connected.Add( key );
				queue.Add( key );
			}
		}
		foreach ( var id in _required ) if ( !order.Contains( id ) ) order.Add( id );
		_required = order;
	}

	void Dependencies( SBProgram release, List<string> queue )
	{
		if ( release.Requires == "" ) return;
		foreach ( var id in release.Requires.Split( ',' ) )
			if ( _connected.Add( id ) ) queue.Add( id );
	}
	bool Refuse( string problem )
	{
		if ( Reason == "" ) Reason = problem;
		return false;
	}

	bool Choose( SBProgram candidate )
	{
		if ( --_remaining < 0 ) return false;
		var id = candidate.Id;
		if ( !SBRegistryWire.Version( candidate.Version ) ) return Refuse( "Invalid version for " + id + "." );
		if ( Installed.ContainsKey( id ) && Installed[id] != candidate && candidate != Draft )
		{
			var change = SBHooks.Contract( Installed[id], candidate );
			if ( change != "" ) return Refuse( change );
		}
		var move = id != _root && (!Installed.ContainsKey( id ) || Installed[id] != candidate);
		if ( move && _moves + 1 >= _best ) return false;
		var count = _required.Count;
		if ( move ) _moves++;
		_chosen.Add( id, candidate );
		if ( Links( candidate ) && Search() ) return true;
		if ( move ) _moves--;
		if ( _required.Count > count ) _required.RemoveRange( count, _required.Count - count );
		_chosen.Remove( id );
		return false;
	}

	// A damaged or disabled installation can be repaired one module at a time. The exemption
	// only covers the original pair: every replaced provider or consumer must pass validation.
	bool Existing( SBProgram consumer, string id )
	{
		if ( consumer.Id == _root || id == _root || Changing.Contains( id ) || Changing.Contains( consumer.Id ) ) return false;
		if ( !Installed.ContainsKey( consumer.Id ) || Installed[consumer.Id] != consumer ) return false;
		if ( !_chosen.ContainsKey( id ) ) return !Installed.ContainsKey( id ) || Disabled.Contains( id );
		return Installed.ContainsKey( id ) && _chosen[id] == Installed[id];
	}

	bool Links( SBProgram candidate )
	{
		foreach ( var consumer in _chosen.Values )
		{
			if ( consumer.Requires == "" ) continue;
			foreach ( var id in consumer.Requires.Split( ',' ) )
			{
				if ( consumer != candidate && id != candidate.Id ) continue;
				if ( id == consumer.Id ) return Refuse( id + " cannot require itself." );
				if ( Existing( consumer, id ) ) continue;
				if ( !Disabled.Contains( consumer.Id ) && Disabled.Contains( id ) ) return Refuse( consumer.Id + " requires " + id + ". Enable it first." );
				if ( !_required.Contains( id ) ) _required.Add( id );
				if ( !_chosen.ContainsKey( id ) ) continue;
				if ( !consumer.Imports.ContainsKey( id ) ) continue;
				var problem = SBHooks.Problem( consumer, id, _chosen[id] );
				if ( problem != "" && _chosen[id] == Draft ) return Refuse( problem + " Used by " + consumer.Id + ". Update " + consumer.Id + " too, or keep it." );
				if ( problem != "" && Installed.ContainsKey( _root ) && SBRegistryWire.Newer( Installed[_root].Version, _chosen[_root].Version ) )
				{
					var pin = consumer.Imports[id];
					if ( consumer.Id == _root && !pin.EndsWith( "+" ) && SBRegistryWire.Newer( _chosen[id].Version, pin ) )
						return Refuse( "Roll back " + id + " to " + pin + " before " + consumer.Id + ". If " + consumer.Id + " blocks it, remove " + consumer.Id + " first." );
					if ( id == _root ) return Refuse( consumer.Id + " requires " + id + "@" + pin + ". Update or remove " + consumer.Id + " before rolling back " + id + "." );
				}
				if ( problem != "" ) return Refuse( consumer.Id + ": " + problem );
			}
		}
		return true;
	}

	bool Search()
	{
		if ( _required.Count > Limit ) return Refuse( "At most 24 installed projects." );
		if ( _chosen.Count == _required.Count ) return Sort();
		var id = Next();
		if ( id is null ) return false;
		if ( Installed.ContainsKey( id ) && Choose( Installed[id] ) ) return true;
		if ( _options.ContainsKey( id ) && (_connected.Contains( id ) || !Installed.ContainsKey( id )) )
		{
			foreach ( var option in _options[id] )
			{
				if ( _remaining <= 0 ) break;
				if ( Choose( option ) ) return true;
			}
		}
		return Refuse( "No compatible release of " + id + " is available. Choose another version or install " + id + " first." );
	}

	// Fix conflicts before branching over releases that could stay installed. Once a solution
	// exists, only inspect branches which could change fewer modules. Ties keep the newest option.
	string Next()
	{
		string first = null;
		string forced = null;
		var cost = _moves;
		foreach ( var id in _required )
		{
			if ( _chosen.ContainsKey( id ) ) continue;
			first ??= id;
			if ( Installed.ContainsKey( id ) && Stays( Installed[id] ) ) continue;
			forced ??= id;
			if ( ++cost >= _best ) return null;
		}
		return forced ?? first;
	}

	bool Stays( SBProgram current )
	{
		foreach ( var id in current.Imports.Keys )
			if ( _chosen.ContainsKey( id ) && !Existing( current, id ) && SBHooks.Problem( current, id, _chosen[id] ) != "" ) return false;
		foreach ( var consumer in _chosen.Values )
			if ( consumer.Imports.ContainsKey( current.Id ) && (_root == consumer.Id || !Installed.ContainsKey( consumer.Id ) || Installed[consumer.Id] != consumer)
				&& SBHooks.Problem( consumer, current.Id, current ) != "" ) return false;
		return true;
	}

	bool Sort()
	{
		var ids = Ids( _chosen );
		var ordered = new List<SBProgram>();
		var placed = new HashSet<string>();
		for ( int pass = 0; pass < ids.Count; pass++ )
		{
			var before = placed.Count;
			foreach ( var id in ids )
			{
				if ( placed.Contains( id ) ) continue;
				var module = _chosen[id];
				var ready = true;
				if ( module.Requires != "" ) foreach ( var dependency in module.Requires.Split( ',' ) )
					if ( !placed.Contains( dependency ) && _chosen.ContainsKey( dependency ) ) { ready = false; break; }
				if ( !ready ) continue;
				placed.Add( id );
				ordered.Add( module );
			}
			if ( placed.Count == ids.Count )
			{
				_best = _moves;
				Result = ordered;
				return _best == 0;
			}
			if ( placed.Count == before ) break;
		}
		foreach ( var id in ids ) if ( !placed.Contains( id ) ) return Refuse( "Dependency loop involving " + id + ". Choose a release without the loop." );
		return false;
	}
}
