/// <summary>The card and its confirmation share the same map identity, thumbnail and server favourite.</summary>
public sealed class SuperuserMapsDetail : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _thumb;
	Sandbox.UI.Label _glyph;
	Sandbox.UI.Label _title;
	Sandbox.UI.Label _ident;
	Sandbox.UI.Label _org;
	Sandbox.UI.Label _summary;
	SuperuserChip _active;
	SuperuserIconButton _star;
	SuperuserButton _change;
	string _shownThumb = "";

	public SuperuserMapsInfo Map { get; private set; }
	public bool Waiting => Map is not null && Map.Thumb != _shownThumb;

	// A null change action means this is already inside the confirmation, with room for the author and description.
	public SuperuserMapsDetail( System.Action change, System.Action favourite )
	{
		AddClass( "maps-detail" );
		_thumb = AddChild<Sandbox.UI.Panel>( "maps-media" );
		_glyph = SuperuserIcons.Add( _thumb, "flag" );
		_glyph.AddClass( "maps-fallback" );
		_thumb.AddChild<Sandbox.UI.Panel>( "maps-shade" );
		var badges = _thumb.AddChild<Sandbox.UI.Panel>( "maps-badges" );
		_active = StatusBadge.Add( badges, SuperuserLocale.Text( "Active" ), "ok" );
		_star = badges.AddChild( new SuperuserIconButton( "star", "", "", favourite ) );
		_star.AddClass( "maps-star" );
		if ( change is not null )
		{
			_change = _thumb.AddChild( new SuperuserButton( "", "secondary maps-change", change ) );
			// The card is the keyboard target for this same action.
			_change.AcceptsFocus = false;
		}
		_title = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "maps-title" ) ) );
		_ident = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "maps-ident" ) ) );
		if ( change is null )
		{
			_org = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "maps-org" ) ) );
			_summary = SuperuserText.Clamp( AddChild( new Sandbox.UI.Label( "", "maps-summary" ) ), 4, 18f );
		}
	}

	public void SizeThumbnail( float width )
	{
		_thumb.Style.Height = Sandbox.UI.Length.Pixels( width * 9f / 16f );
	}

	public void Show( SuperuserMapsInfo map, SuperuserMapsSeen seen, bool mayFavourite )
	{
		var changed = map != Map;
		Map = map;
		if ( map is null ) return;
		var current = seen is not null && seen.Map == map.Ident;
		var favourite = seen is not null && seen.Favourites().Contains( map.Ident );
		var editable = mayFavourite && seen is not null && seen.Heard && SuperuserMapsLists.IsIdent( map.Ident );
		_active.SetClass( "hidden", !current );
		_star.SetClass( "hidden", !favourite && !editable );
		_star.SetClass( "saved", favourite );
		_star.SetIcon( favourite ? "star-filled" : "star" );
		_star.SetEnabled( editable, "" );
		if ( _change is not null ) _change.Text = SuperuserLocale.Text( current ? "Restart Map" : "Change Map" );
		if ( !changed ) return;
		_title.Text = map.Title;
		_ident.Text = map.Ident;
		if ( _change is null )
		{
			_org.Text = map.Org;
			_org.SetClass( "hidden", map.Org == "" );
			_summary.Text = map.Summary;
			_summary.SetClass( "hidden", map.Summary == "" );
		}
		_glyph.SetClass( "hidden", map.Thumb != "" );
		// Do not leave an unrelated image behind a new title while it waits for its reveal slot.
		if ( _shownThumb != "" && map.Thumb != _shownThumb ) Forget();
	}

	public void Reveal()
	{
		if ( !Waiting ) return;
		_shownThumb = Map.Thumb;
		_thumb.Style.SetBackgroundImage( _shownThumb );
	}

	public void Forget()
	{
		_shownThumb = "";
		_thumb.Style.BackgroundImage = null;
	}
}
