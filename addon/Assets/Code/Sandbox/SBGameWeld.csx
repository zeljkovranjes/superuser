/// <summary>Sandbox supplies the two actual selections only as the parents of the new weld anchors.
/// Easy Weld has already moved the first object's network root by then. Both callbacks are synchronous.</summary>
public sealed class SBGameWeld
{
	Dictionary<GameObject, Transform> _before = new Dictionary<GameObject, Transform>();
	ToolMode _tool;
	Connection _player;

	public void Clear()
	{
		_tool = null;
		_player = null;
		_before.Clear();
	}

	public void Begin( IToolActionEvents.ActionData e )
	{
		Clear();
		// Neither the RPC's first selection nor its placement mode is exposed by ActionData.
		// Keep the transforms for this call only. Never accept a partial snapshot.
		foreach ( var item in e.Tool.Scene.GetAllObjects( false ) )
		{
			if ( _before.Count >= 32768 )
			{
				Clear();
				e.Cancelled = true;
				return;
			}
			_before[item] = item.WorldTransform;
		}
		_player = e.Player;
		_tool = e.Tool;
	}

	public bool Reject( SuperuserHostState state, SBWorldSignalHub hub, IToolActionEvents.PostActionData e )
	{
		var created = e.CreatedObjects;
		if ( _tool != e.Tool || _player != e.Player || created is null || created.Count != 2 ) return false;
		var a = created[0];
		var b = created[1];
		if ( !a.IsValid() || !b.IsValid() || a.IsRoot || b.IsRoot ) return false;
		var first = a.Parent;
		var second = b.Parent;
		var moving = first.Network.RootGameObject ?? first;
		if ( !_before.ContainsKey( moving ) || !_before.ContainsKey( first ) || !_before.ContainsKey( second ) ) return false;
		var original = _before[moving];
		var changed = !original.Equals( moving.WorldTransform );
		var start = _before[first].PointToWorld( a.LocalPosition );
		var end = _before[second].PointToWorld( b.LocalPosition );
		var name = e.Tool.TypeDescription.ToString().ToLowerInvariant();
		var deny = !start.IsFinite || !end.IsFinite || changed && SBWorldSignalScene.MapFixture( first );
		if ( hub is not null && hub.DenyWeld( e.Player, name, first, second, start, end ) ) deny = true;
		if ( !deny )
		{
			foreach ( var script in state.Modules.Scripts.Active )
			{
				if ( script.Contacts is null || !script.Contacts.DeniesSpan( e.Player, name, start, end ) ) continue;
				deny = true;
				break;
			}
		}
		if ( !deny ) return false;

		// Only these two children were made by this action. Never remove a selected object or its root.
		a.Destroy();
		if ( b.IsValid() && !b.IsDestroyed ) b.Destroy();
		if ( changed )
		{
			moving.WorldTransform = original;
			moving.Transform.ClearInterpolation();
		}
		return true;
	}
}
