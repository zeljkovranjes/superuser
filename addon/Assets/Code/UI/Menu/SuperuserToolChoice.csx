/// <summary>One keyboard or pointer choice. The separate settings action opens the package, not the tool.</summary>
public sealed class SuperuserToolChoice : Sandbox.UI.Panel
{
	SuperuserToolBrowser _browser;
	SuperuserMenuTool _tool;
	Sandbox.UI.Label _icon;
	Sandbox.UI.Label _title;
	Sandbox.UI.Label _group;
	Sandbox.UI.Label _popped;
	SuperuserIconButton _favorite;
	SuperuserIconButton _manage;
	public bool CanManage { get; private set; }

	public SuperuserToolChoice( SuperuserToolBrowser browser )
	{
		_browser = browser;
		AddClass( "tool-choice" );
		_icon = SuperuserIcons.Add( this, "frame" );
		_icon.AddClass( "tool-icon" );
		_title = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "" ) ) );
		_title.AddClass( "tool-title" );
		_popped = SuperuserIcons.Add( this, "window-restore" );
		_group = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "" ) ) );
		_group.AddClass( "tool-group" );
		System.Action manage = () => { Pick( 2 ); };
		_manage = AddChild( new SuperuserIconButton( "settings", SuperuserLocale.Text( "Module details" ), "", manage ) );
		System.Action favorite = () => { Pick( 1 ); };
		_favorite = AddChild( new SuperuserIconButton( "star", "", "", favorite ) );
		_favorite.AddClass( "tool-star" );
	}

	public void Show( SuperuserMenuTool tool, bool current, bool manage )
	{
		_tool = tool;
		CanManage = manage;
		RemoveClass( "hidden" );
		SetClass( "current", current && !tool.Slot.PoppedOut );
		SuperuserIcons.Set( _icon, tool.Icon );
		_title.Text = tool.Title;
		_popped.SetClass( "hidden", !tool.Slot.PoppedOut );
		_group.Text = SuperuserLocale.Text( tool.Detail ? "Module details" : tool.Module != "" ? "Open tool" : tool.Group != "" ? tool.Group : "Section" );
		Tooltip = tool.Slot.PoppedOut ? tool.Hint() : SuperuserLocale.Format( "Open {0}", tool.Title, null, null );
		MarkFavorite();
		_manage.SetClass( "unavailable", !manage );
		Highlight( -1 );
	}

	public void MarkFavorite()
	{
		_favorite.SetIcon( _tool.Favorite ? "star-filled" : "star" );
		_favorite.Rename( SuperuserLocale.Text( _tool.Favorite ? "Remove from favorites" : "Add to favorites" ) );
		_favorite.SetClass( "favorite", _tool.Favorite );
	}

	public void Highlight( int action )
	{
		SetClass( "highlight", action >= 0 );
		_favorite.SetClass( "key-focus", action == 1 );
		_manage.SetClass( "key-focus", action == 2 );
	}

	public void Pick( int action ) => _browser.Pick( this, _tool, action );

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		e.StopPropagation();
		Pick( 0 );
	}
}
