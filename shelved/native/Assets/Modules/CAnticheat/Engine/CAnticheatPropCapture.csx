/// <summary>Track the actual body, not the desired hold distance or a simulated throw. Keep observing after a weapon switch.</summary>
public sealed class CAnticheatPropCapture
{
	public Rigidbody Body { get; private set; }
	ModelRenderer _renderer;
	Model _model;
	BBox _bounds;
	string _path;
	string _source;
	int _id;
	double _heldAt;

	// Only consult the engine's loaded package table. A mount URI is itself the source and model identifier.
	public static string Source( string path )
	{
		if ( string.IsNullOrEmpty( path ) ) return "";
		if ( path.StartsWith( "mount://" ) ) return path;
		var package = Cloud.ResolvePrimaryAsset( path );
		if ( package is null ) return path;
		if ( package.WorkshopId != 0 ) return "Workshop " + package.WorkshopId + " / " + package.FullIdent;
		return package.FullIdent ?? path;
	}

	public void Bind( Rigidbody body )
	{
		Body = body;
		_renderer = body.Components.Get<ModelRenderer>( FindMode.EnabledInSelf );
		var prop = body.Components.Get<Prop>( FindMode.EnabledInSelf );
		// A missing mount may have its own child fallback cube. Never record that cube as the original model.
		if ( _renderer is null && prop is null ) _renderer = body.Components.Get<ModelRenderer>( FindMode.EnabledInSelfAndDescendants );
		var model = _renderer is not null ? _renderer.Model : prop is null ? null : prop.Model;
		Describe( model );
	}

	void Describe( Model model )
	{
		_id++;
		_model = model;
		_path = model is null ? "" : model.ResourcePath ?? "";
		if ( _path == "" && model is not null ) _path = model.Name ?? "";
		_source = Source( _path );
		if ( _source == _path && !_path.StartsWith( "mount://" ) )
		{
			// A Workshop entity can own the prefab while the visible model is not itself a package.
			var prefab = Body.GameObject.Root.PrefabInstanceSource;
			if ( !string.IsNullOrEmpty( prefab ) )
			{
				var origin = Source( prefab );
				if ( origin != prefab || prefab.StartsWith( "mount://" ) || _path == "" ) _source = origin;
			}
		}
		_bounds = model is not null && model.IsValid() && !model.IsError ? model.Bounds : Body.GameObject.GetLocalBounds();
	}

	// On a host without this mount, Sandbox keeps the spawn's measured bounds beside the collider.
	public void Mount( string title, Vector3 center, Vector3 size )
	{
		if ( _model is not null && _model.IsValid() && !_model.IsError ) return;
		if ( !_path.StartsWith( "mount://" ) )
		{
			_path = "";
			_source = title;
		}
		_bounds = new BBox( center - size * 0.5f, center + size * 0.5f );
	}

	public void Sample( CAnticheatPropBuffer buffer, double now, Vector3 contact, int state )
	{
		if ( Body is null ) return;
		if ( state != SuperuserReplayProps.Released ) _heldAt = now;
		if ( !Body.IsValid() || !Body.Active || Body.GameObject.IsDestroyed || now - _heldAt > CAnticheatClipBuffer.Seconds )
		{
			buffer.Remove( now );
			Body = null;
			_renderer = null;
			_model = null;
			return;
		}
		if ( _renderer is not null )
		{
			if ( !_renderer.IsValid() || !_renderer.Active )
			{
				buffer.Remove( now );
				return;
			}
			if ( _renderer.Model != _model ) Describe( _renderer.Model );
		}
		Component mesh = _renderer is null ? Body : _renderer;
		var position = mesh.WorldPosition;
		var rotation = mesh.WorldRotation;
		var scale = mesh.WorldScale;
		if ( !Body.MotionEnabled ) state = SuperuserReplayProps.Fixed;
		if ( state == SuperuserReplayProps.Beam && mesh.GameObject != Body.GameObject )
		{
			var world = Body.WorldPosition + (contact * Body.WorldScale) * Body.WorldRotation;
			contact = SuperuserReplayProps.Divide( (world - position) * rotation.Inverse, scale );
		}
		if ( buffer.ModelId != _id ) buffer.Describe( _id, _path, _source, _bounds );
		buffer.Sample( now, position, rotation, scale, contact, state );
	}
}
