/// <summary>
/// Adds dupes to a list: Sandbox's own Workshop browser and saved dupes, where a click adds the dupe instead of
/// loading it, a field for a Workshop link, and what the list holds. Sandbox shows scripts no Workshop number for a tile,
/// so a click adds the dupe's text (one version) and only a link adds the number, which follows updates.
/// </summary>
public sealed class SuperuserDupeBrowser : Sandbox.UI.Panel
{
	const float Patience = 30f;
	const string Workshop = "workshop";
	const string Saves = "saves";
	const string Listed = "list";

	SuperuserModal _modal;
	SuperuserMenuData _data;
	SuperuserMenuSetting _setting;
	SuperuserSegmented _tabs;
	SuperuserChip _count;
	SuperuserTextField _link;
	SuperuserButton _add;
	SuperuserButton _clear;
	Sandbox.UI.Label _status;
	string _hint = "";
	Sandbox.UI.Panel _workshop;
	Sandbox.UI.Panel _saves;
	Sandbox.UI.Panel _list;
	string _value;
	int _version = -1;
	int _request;
	string _pending = "";

	// What is being added: a clicked tile, its data once Sandbox started "dragging" it, or a linked dupe
	WorkshopIcon _tile;
	DragData _drag;
	DuplicatorSpawner _linked;
	string _number = "";
	float _until;

	bool Busy => _tile is not null || _drag is not null || _linked is not null || _request != 0;

	public static void Open( Sandbox.UI.Panel owner, string key )
	{
		var root = SuperuserMenuSections.Root( owner );
		var setting = root is null ? null : SuperuserModulesDetail.Setting( root.Data.Settings(), key );
		if ( setting is null ) return;
		var modal = SuperuserModal.Open( owner, "l", SuperuserLocale.Text( setting.Title ), "" );
		modal.StyleSheet.Load( "/Code/UI/Components/SuperuserAssetPickerModal.scss" );
		modal.StyleSheet.Load( "/Code/Sandbox/Props/UI/SuperuserDupeBrowser.scss" );
		modal.AddClass( "asset-picker dupe-picker" );
		modal.Body.RemoveClass( "superuser-scroll" );
		modal.Body.AddChild( new SuperuserDupeBrowser() ).Build( modal, setting );
	}

	void Build( SuperuserModal modal, SuperuserMenuSetting setting )
	{
		AddClass( "asset-browser dupe-browser" );
		_modal = modal;
		_setting = setting;
		_data = SuperuserMenuSections.Data( this );
		_count = SuperuserStatusBadge.Add( modal.Tools, "", "muted" );
		var nav = AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_tabs.Add( Workshop, SuperuserLocale.Text( "Workshop" ), "", "" );
		_tabs.Add( Saves, SuperuserLocale.Text( "Your saved dupes" ), "", "" );
		_tabs.Add( Listed, SuperuserLocale.Text( "In list" ), "", "" );
		System.Action<string> show = Show;
		_tabs.Changed = show;

		var controls = AddChild<Sandbox.UI.Panel>( "asset-controls" );
		_link = SuperuserSearchInput.Plain( controls, SuperuserLocale.Text( "Paste a Steam Workshop link or number..." ), "", SuperuserSettingDefinition.MaximumBlocklistItemLength );
		System.Func<string, bool> keys = button =>
		{
			if ( button != "enter" && button != "pad_enter" ) return false;
			AddLink();
			return true;
		};
		_link.Keys = keys;
		System.Action add = AddLink;
		_add = controls.AddChild( new SuperuserButton( SuperuserLocale.Text( "Add" ), "secondary", add ) );
		_status = AddChild( new Sandbox.UI.Label( "", "dupe-status" ) );
		_status.Tokenize = false;
		_workshop = AddChild<Sandbox.UI.Panel>( "dupe-page" );
		_saves = AddChild<Sandbox.UI.Panel>( "dupe-page hidden" );
		_list = AddChild<Sandbox.UI.Panel>( "dupe-page dupe-list superuser-scroll hidden" );
		_workshop.AddChild<WorkshopBrowser>().IsDupe = true;

		System.Action clear = Clear;
		_clear = modal.AddAction( SuperuserLocale.Text( "Clear List" ), "ghost", clear );
		_clear.AddClass( "asset-clear" );
		System.Action done = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Done" ), "secondary", done );
		_tabs.Set( Workshop, true );
	}

	void Show( string tab )
	{
		_workshop.SetClass( "hidden", tab != Workshop );
		_saves.SetClass( "hidden", tab != Saves );
		_list.SetClass( "hidden", tab != Listed );
		if ( tab == Saves )
		{
			_saves.DeleteChildren( true );
			_saves.AddChild<DupesLocal>().Tool = Tool();
		}

		_hint = SuperuserLocale.Text( tab == Workshop ? "Click a dupe to add this version of it. Add it by link to also cover the author's later updates."
			: tab == Saves ? "Click a dupe to add it. This also loads it into your duplicator."
			: "Entries added by link also cover updates." );
		Say( _hint, false );
	}

	// ---- A clicked Workshop tile

	static WorkshopIcon Tile( Sandbox.UI.Panel panel )
	{
		foreach ( var parent in panel.AncestorsAndSelf )
			if ( parent is WorkshopIcon tile ) return tile;
		return null;
	}

	// Set as the button goes down, before the click: Sandbox gives the tile its own action again on every redraw
	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		var tile = Tile( e.Target );
		if ( tile is null ) return;
		System.Action add = () => { AddTile( tile ); };
		tile.OnActivate = add;
	}

	// A tile hands its title and text to a drag, and to nothing else a script may read. The drag never reaches the
	// cursor: Take ends it in the same frame it starts.
	void AddTile( WorkshopIcon tile )
	{
		if ( Busy ) return;
		_tile = tile;
		_until = RealTime.Now + Patience;
		Say( SuperuserLocale.Text( "Loading the dupe from Steam..." ), false );
		tile.CreateEvent( new Sandbox.UI.DragEvent( "ondragstart", tile, Vector2.Zero, Vector2.Zero ) );
	}

	void Take()
	{
		var data = DragHandler.Current;
		if ( data is null || data.Source != _tile ) return;
		DragHandler.StopDragging();
		_drag = data;
		_tile = null;
	}

	// ---- An own saved dupe

	static DuplicatorTool Tool() => Player.FindLocalPlayer()?.GetComponentInChildren<DuplicatorTool>( true );

	// The tile's own click ran first and put the dupe in the player's duplicator
	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		var saved = false;
		foreach ( var parent in e.Target.AncestorsAndSelf ) saved |= parent is LocalDupeIcon;
		if ( !saved || Busy ) return;
		var tool = Tool();
		if ( tool is null || string.IsNullOrEmpty( tool.CopiedJson ) )
			Say( SuperuserLocale.Text( "Sandbox reads your saved dupes with the toolgun. Spawn with a toolgun first." ), true );
		else AddText( tool.CopiedJson, SuperuserLocale.Text( "Saved dupe" ) + " (" + Math.Max( 1, tool.CopiedJson.Length / 1024 ) + " KB)" );
	}

	// ---- A Workshop link

	void AddLink()
	{
		if ( Busy ) return;
		_number = SuperuserDupePolicy.Number( _link.Text );
		if ( _number == "" )
		{
			Say( SuperuserLocale.Text( "Enter a Steam Workshop link or number, like 3857198256." ), true );
			return;
		}

		if ( SuperuserDupePolicy.Stored( _value, _number ) is not null )
		{
			Say( SuperuserLocale.Text( "Already in the list." ), true );
			return;
		}

		Say( SuperuserLocale.Text( "Loading the dupe from Steam..." ), false );
		_until = RealTime.Now + Patience;
		_linked = new DuplicatorSpawner( _number, "workshop" );
	}

	// ---- Changes

	void AddText( string json, string title ) => Add( SuperuserDupePolicy.Version( json.Length, json.Md5() ), title );

	void Add( string id, string title )
	{
		var entry = SuperuserDupePolicy.Entry( id, title );
		if ( SuperuserDupePolicy.Stored( _value, entry ) is not null )
		{
			Say( SuperuserLocale.Text( "Already in the list." ), true );
			return;
		}

		Send( entry, true );
	}

	void Send( string entry, bool add )
	{
		var name = SuperuserDupePolicy.Title( entry );
		if ( name == "" ) name = SuperuserDupePolicy.Id( entry );
		_pending = SuperuserLocale.Format( add ? "Added {0}." : "Removed {0}.", name, null, null );
		_request = SuperuserMenuSettingRow.ChangeItem( this, _setting.Key, entry, add );
		if ( _request == 0 ) Say( SuperuserLocale.Text( "Could not send this change." ), true );
	}

	void Clear()
	{
		if ( Busy || string.IsNullOrEmpty( _value ) ) return;
		var before = _value;
		System.Action confirm = () =>
		{
			if ( !IsValid || Busy || before != _value ) return;
			_pending = SuperuserLocale.Text( "Cleared." );
			_request = SuperuserMenuSettingRow.ClearList( this, _setting );
		};
		SuperuserModal.Confirm( this, SuperuserLocale.Text( "Clear this list?" ), SuperuserLocale.Text( _setting.Title ), _clear.Text, confirm );
	}

	void Say( string text, bool problem )
	{
		_status.Text = text;
		_status.SetClass( "problem", problem );
		_status.SetClass( "news", !problem && text != _hint );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _data is null || _modal.Layer.IsClosing ) return;
		if ( _version != _data.Version() && !Refresh() ) return;
		if ( _tile is not null ) Take();
		if ( _drag is not null && _drag.Data is string text && text != "" )
		{
			var title = _drag.Title;
			_drag = null;
			AddText( text, title );
		}
		else if ( _linked is not null && _linked.Json is not null )
		{
			var name = _linked.DisplayName ?? "";
			_linked = null;
			_link.Text = "";
			Add( _number, name.StartsWith( "#" ) ? "" : name );
		}
		else if ( (_tile is not null || _drag is not null || _linked is not null)
			&& (RealTime.Now > _until || _linked is not null && _linked.Loading.IsCompleted) )
		{
			_tile = null;
			_drag = null;
			_linked = null;
			Say( SuperuserLocale.Text( "Steam didn't return this dupe. Check that it is a public Sandbox dupe, then try again." ), true );
		}

		if ( _request != 0 ) Answer();
		_add.SetEnabled( !Busy, "" );
		_clear.SetEnabled( !Busy && !string.IsNullOrEmpty( _value ), "" );
	}

	void Answer()
	{
		var result = _data.Result( _request );
		if ( result is not null && result.State == "pending" ) return;
		_request = 0;
		var ok = result is not null && result.State == "ok";
		Say( ok ? _pending : result is null ? SuperuserLocale.Text( "Could not send this change." ) : result.Text, !ok );
	}

	bool Refresh()
	{
		_version = _data.Version();
		var setting = SuperuserModulesDetail.Setting( _data.Settings(), _setting.Key );
		if ( setting is null )
		{
			_modal.Close();
			return false;
		}

		_setting = setting;
		if ( _value != setting.Value ) Fill( setting.Value ?? "" );
		return true;
	}

	void Fill( string value )
	{
		_value = value;
		_list.DeleteChildren( true );
		var count = 0;
		foreach ( var entry in value.Split( ',' ) )
		{
			var id = SuperuserDupePolicy.Id( entry );
			if ( id == "" ) continue;
			count++;
			var number = SuperuserDupePolicy.IsNumber( id );
			var title = SuperuserDupePolicy.Title( entry );
			var row = _list.AddChild<Sandbox.UI.Panel>( "dupe-row" );
			var words = row.AddChild<Sandbox.UI.Panel>( "dupe-words" );
			var name = SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( title == "" ? id : title, "dupe-title" ) ) );
			name.Tokenize = false;
			words.AddChild( new Sandbox.UI.Label( number ? SuperuserLocale.Format( "Workshop {0}, with its updates", id, null, null )
				: SuperuserLocale.Text( "This version only" ), "dupe-kind" ) );
			System.Action remove = () => { if ( !Busy ) Send( entry, false ); };
			row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Remove" ), "secondary", remove ) );
		}

		if ( count == 0 ) SuperuserEmptyState.Add( _list, SuperuserLocale.Text( "No dupes in this list yet" ) );
		_count.Set( SuperuserLocale.Text( "In list" ) + " (" + count + ")", count > 0 ? "info" : "muted" );
	}
}
