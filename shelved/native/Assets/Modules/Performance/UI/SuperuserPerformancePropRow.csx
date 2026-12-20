/// <summary>A pooled footprint row. Buttons always act on the current binding, never the row's rank.</summary>
public sealed class SuperuserPerformancePropRow : Sandbox.UI.Panel
{
	SuperuserPerformanceProps _view;
	string _kind;
	Sandbox.UI.Panel _picture;
	Sandbox.UI.IconPanel _fallback;
	Sandbox.UI.Label _model;
	Sandbox.UI.Panel _owner;
	SuperuserAvatar _avatar;
	Sandbox.UI.Label _name;
	Sandbox.UI.Label _props;
	Sandbox.UI.Label _awake;
	Sandbox.UI.Label _spawns;
	SuperuserButton _freeze;
	SuperuserButton _clean;
	SuperuserButton _profile;
	JsonObject _item;
	string _path = "";
	bool _requested;
	bool _profiles;
	public string Source => _kind == "npc" ? SuperuserMenuHostRows.Text( _item, "source" ) : "";

	public SuperuserPerformancePropRow( SuperuserPerformanceProps view, string kind, int index )
	{
		_view = view;
		_kind = kind;
		AddClass( "table-row" );
		SetClass( "alt", index % 2 == 1 );
		if ( kind == "players" ) Owner( "perf-identity" );
		else
		{
			var cell = AddChild<Sandbox.UI.Panel>( "table-cell grow player-cell perf-identity" );
			if ( kind == "npc" ) StatusBadge.Add( cell, "NPC", "info" );
			else
			{
				_picture = cell.AddChild<Sandbox.UI.Panel>( "perf-thumbnail" );
				_fallback = _picture.AddChild( new Sandbox.UI.IconPanel( "inventory_2" ) );
			}
			_model = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "", "perf-path" ) ) );
		}
		_props = AddChild( new Sandbox.UI.Label( "", "table-cell right perf-number" ) );
		_awake = AddChild( new Sandbox.UI.Label( "", "table-cell right perf-number" ) );
		if ( kind == "detail" ) return;
		if ( kind == "players" )
		{
			_spawns = AddChild( new Sandbox.UI.Label( "", "table-cell right perf-rate" ) );
			_model = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "table-cell grow perf-trailing perf-top-model muted" ) ) );
		}
		else if ( kind == "models" ) Owner( "perf-trailing" );
		else AddChild( new Sandbox.UI.Label( "—", "table-cell grow perf-trailing muted" ) );

		var tools = AddChild<Sandbox.UI.Panel>( "perf-row-tools" );
		if ( kind == "players" )
		{
			System.Action freeze = () => view.Freeze( _item );
			_freeze = tools.AddChild( new SuperuserButton( SuperuserLocale.Text( "Freeze Props" ), "ghost", freeze ) );
		}
		System.Action clean = () =>
		{
			if ( _item is null ) return;
			if ( kind == "npc" ) view.Category( "npc", Source, "NPC class" );
			else view.Confirm( _item );
		};
		_clean = tools.AddChild( new SuperuserButton( SuperuserLocale.Text( kind == "players" ? "Clear Props" : "Clear All" ), "ghost destructive", clean ) );
		if ( kind == "players" )
		{
			System.Action profile = () => view.Profile( _item );
			_profile = tools.AddChild( new SuperuserButton( SuperuserLocale.Text( "Open Profile" ), "ghost perf-link", profile ) );
		}
	}

	void Owner( string column )
	{
		_owner = AddChild<Sandbox.UI.Panel>( "table-cell grow player-cell " + column );
		_avatar = _owner.AddChild( new SuperuserAvatar() );
		_name = _owner.AddChild( new Sandbox.UI.Label( "", "player-name" ) );
	}

	public void Show( JsonObject item, bool profiles, bool clean )
	{
		_item = item;
		RemoveClass( "hidden" );
		var player = _kind == "players";
		var npc = _kind == "npc";
		var count = item[player ? "props" : "count"].ToString();
		if ( _props.Text != count ) _props.Text = count;
		var awake = npc ? -1 : item["awake"].GetValue<int>();
		var activity = npc ? "—" : awake.ToString();
		if ( _awake.Text != activity )
		{
			_awake.Text = activity;
			_awake.SetClass( "muted", awake <= 0 );
			_awake.SetClass( "warn", awake >= 25 && awake < 50 );
			_awake.SetClass( "error", awake >= 50 );
		}
		var path = SuperuserMenuHostRows.Text( item, player ? "topModel" : npc ? "source" : "model" );
		if ( path == "" ) path = "—";
		if ( _model.Text != path ) _model.Text = path;
		if ( _picture is not null && path != _path )
		{
			_path = path;
			_picture.Style.BackgroundImage = null;
			_fallback.RemoveClass( "hidden" );
			_requested = false;
		}
		if ( _kind == "detail" ) return;
		if ( !npc )
		{
			var id = SuperuserMenuHostRows.Text( item, "id" );
			_profiles = profiles && id != "";
			_avatar.Show( id );
			var name = SuperuserMenuHostRows.Text( item, player ? "name" : "owners" );
			if ( _name.Text != name ) _name.Text = name;
			_owner.SetClass( "perf-profile", !player && _profiles );
		}
		if ( player )
		{
			_name.SetClass( "online", SuperuserMenuHostRows.Bool( item, "online" ) );
			var spawns = item["spawns"].ToString();
			if ( _spawns.Text != spawns ) _spawns.Text = spawns;
			clean = clean && SuperuserPerformanceProps.Manageable( item );
			_freeze.SetClass( "hidden", !clean );
			_profile.SetClass( "hidden", !_profiles );
		}
		else if ( !npc ) clean = clean && SuperuserMenuHostRows.Text( item, "token" ) != "";
		_clean.SetClass( "hidden", !clean );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		if ( _item is null ) return;
		if ( _kind == "players" ) _view.Inspect( _item );
		else if ( _profiles && _owner.HasHovered ) _view.Profile( _item );
	}

	public void Clear()
	{
		AddClass( "hidden" );
		_item = null;
		if ( _avatar is not null ) _avatar.Show( "" );
		if ( _path == "" ) return;
		_path = "";
		_picture.Style.BackgroundImage = null;
	}

	/// <summary>Ask for an installed model's picture once it scrolls into view. No cloud fetches.</summary>
	public Task Reveal( Rect visible )
	{
		if ( _requested || _path == "" ) return null;
		var rect = Box.Rect;
		if ( rect.Bottom <= visible.Top || rect.Top >= visible.Bottom ) return null;
		_requested = true;
		if ( !_path.EndsWith( ".vmdl" ) || _path.Contains( ':' ) || _path.Contains( ".." ) || _path.StartsWith( "/" ) ) return null;
		if ( !FileSystem.Mounted.FileExists( _path + "_c" ) && !FileSystem.Mounted.FileExists( _path ) ) return null;
		return LoadPicture( _path );
	}

	async Task LoadPicture( string path )
	{
		var texture = await Texture.LoadAsync( "thumb:" + path );
		if ( !IsValid || _path != path || !texture.IsValid() || texture.IsError ) return;
		_picture.Style.SetBackgroundImage( texture );
		_fallback.AddClass( "hidden" );
	}
}
