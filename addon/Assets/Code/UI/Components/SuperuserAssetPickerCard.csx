/// <summary>Only visible rows own panels or request textures. A recycled card never adopts a late result.</summary>
public sealed class SuperuserAssetPickerCard : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _frame;
	Sandbox.UI.IconPanel _icon;
	SuperuserChip _status;
	Sandbox.UI.Label _badge;
	Sandbox.UI.Label _title;
	Sandbox.UI.Label _path;
	SuperuserButton _action;
	SuperuserPropAsset _asset;
	SuperuserAssetPickerModal _picker;
	bool _requested;

	public SuperuserAssetPickerCard( SuperuserAssetPickerModal picker )
	{
		_picker = picker;
		AddClass( "asset-card" );
		_frame = AddChild<Sandbox.UI.Panel>( "asset-thumb" );
		_icon = _frame.AddChild( new Sandbox.UI.IconPanel( "inventory_2" ) );
		_icon.AddClass( "asset-icon" );
		_status = SuperuserStatusBadge.Add( _frame, picker.Listed, picker.Tone );
		_badge = SuperuserText.Clip( _frame.AddChild( new Sandbox.UI.Label( "", "asset-badge" ) ) );
		_badge.Tokenize = false;
		_status.AddClass( "asset-status" );
		var meta = AddChild<Sandbox.UI.Panel>( "asset-meta" );
		var line = meta.AddChild<Sandbox.UI.Panel>( "asset-name" );
		_title = SuperuserText.Clip( line.AddChild( new Sandbox.UI.Label( "", "asset-title" ) ) );
		_title.Tokenize = false;
		SuperuserStatusBadge.Add( line, SuperuserLocale.Text( "Manual ID" ), "muted" ).AddClass( "manual-id" );
		_path = SuperuserText.Clip( meta.AddChild( new Sandbox.UI.Label( "", "asset-path" ) ) );
		_path.Tokenize = false;
		System.Action toggle = () => { if ( _asset is not null ) _picker.Toggle( _asset ); };
		_action = meta.AddChild( new SuperuserButton( "", "secondary", toggle ) );
	}

	public void Show( SuperuserPropAsset item, float height )
	{
		_frame.Style.Height = Sandbox.UI.Length.Pixels( height );
		if ( item != _asset )
		{
			_asset = item;
			_requested = false;
			_frame.Style.BackgroundImage = null;
			_icon.RemoveClass( "hidden" );
		}
		SetClass( "vacant", item is null );
		SetClass( "unavailable", item is not null && item.Disabled );
		if ( item is null )
		{
			_action.SetEnabled( false, "" );
			return;
		}
		_icon.Text = item.Icon != "" ? item.Icon : item.Manual ? "description" : "inventory_2";
		_title.Text = item.Title;
		_path.Text = item.Subtitle == "" ? item.Key : item.Subtitle;
		_badge.Text = item.Badge;
		_badge.SetClass( "hidden", item.Badge == "" );
		SetClass( "manual", item.Manual );
		SetClass( "selected", item.Listed );
		_status.SetClass( "hidden", !item.Listed );
		_action.Text = item.Listed ? _picker.RemoveLabel : _picker.AddLabel;
		_action.SetEnabled( !_picker.Busy && !item.Disabled, "" );
	}

	public Task StartThumbnail()
	{
		if ( _asset is null || _requested || _asset.Thumb == "" ) return null;
		_requested = true;
		return Load( _asset );
	}

	async Task Load( SuperuserPropAsset wanted )
	{
		var texture = await Texture.LoadAsync( wanted.Thumb );
		if ( !IsValid || _asset != wanted || !texture.IsValid() || texture.IsError ) return;
		_frame.Style.SetBackgroundImage( texture );
		_icon.AddClass( "hidden" );
	}

	public string HoverPath() => _asset is not null && _path.HasHovered ? _asset.Key : "";
}
