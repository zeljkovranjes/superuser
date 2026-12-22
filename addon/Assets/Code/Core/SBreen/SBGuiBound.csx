/// <summary>Per-mount input references and presentation state. Any two subjects can share their immutable layout.</summary>
public sealed class SBGuiBound
{
	SBGuiPlan _root, _target;
	SBGuiSlots _routing, _slots;
	SBDesign _choice;
	string _subject;
	int _publication, _revision;
	bool _building;
	public bool TracksProjection => _slots is null || _slots.TracksProjection || _routing is not null && _routing.TracksProjection;

	public bool Moved( SBFollowProjection p ) => _slots is not null && _slots.TracksProjection && _slots.Moved( p )
		|| _routing is not null && _routing.TracksProjection && _routing.Moved( p );
	public bool Pending( SBGuiRun run ) => _building || _publication != run.Templates.Version || _revision != run.State.Revision
		|| _slots is null || Moved( run.Projected );

	public static bool Apply( SBGuiTree tree, SBGuiSlots slots )
	{
		var links = slots.Plan.Links;
		var changed = false;
		for ( int i = 0; i < links.Count; i++ )
		{
			var link = links[i];
			var node = tree.Ordered[link.Index];
			if ( !link.Update( node, slots ) ) continue;
			changed = true;
			if ( tree.Partial ) tree.Updates.Add( node );
		}
		slots.Fresh = false;
		return changed;
	}

	public bool Draw( SBGuiRun run, double now )
	{
		var cache = run.Templates;
		var reset = _root is null || _publication != cache.Version || _subject != run.Subject;
		var tree = run.Tree;
		_building = true;
		if ( reset )
		{
			var current = cache.Resolve( run, run.Designs?.Active, now );
			if ( current is null ) return false;
			if ( current.Error is not null ) throw new Exception( current.Error );
			_root = current;
			_publication = cache.Version;
			_subject = run.Subject;
			_routing = current.Routes.Count == 0 ? null : new SBGuiSlots( run, current );
			_target = null;
			_choice = current.Design;
		}
		var inputs = _routing is not null && _routing.Refresh( run );
		if ( inputs ) _choice = _root.Select( _routing, run.Designs );
		var next = _choice == _root.Design ? _root : _target is not null && _target.Design == _choice ? _target : cache.Resolve( run, _choice, now );
		if ( next is null ) return false;
		if ( next.Error is not null ) { _choice = _root.Design; next = _root; }
		_building = false;
		_revision = run.State.Revision;
		var fresh = next != _target;
		if ( fresh )
		{
			_target = next;
			_slots = next == _root && _routing is not null ? _routing : new SBGuiSlots( run, next );
			_slots.Fresh = true;
			run.Follow = next.Follow;
			tree.Instantiate( next.Tree, run.Subject );
		}
		else
		{
			tree.Partial = true;
			tree.Updates.Clear();
		}
		if ( _routing is not null && _slots != _routing ) _routing.Fresh = false;
		if ( _slots != _routing || fresh ) inputs = _slots.Refresh( run );
		var changed = inputs && Apply( tree, _slots );
		run.Revoked = false;
		run.Dirty = false;
		return fresh || changed;
	}
}
