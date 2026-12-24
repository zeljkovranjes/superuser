/// <summary>At most one page of controls. No author-supplied data goes into a template, URL, class or event.</summary>
public sealed class SBRegistryRow : Sandbox.UI.Panel
{
	SBRegistry _owner;
	Sandbox.UI.Label _title;
	Sandbox.UI.Label _version;
	SuperuserButton _author;
	Sandbox.UI.Label _favorite;
	Sandbox.UI.Panel _stars;
	Sandbox.UI.Label _votes;
	Sandbox.UI.Label _unrated;
	SuperuserButton _category;
	SuperuserChip _trust;
	SuperuserChip _state;
	public SBRegistryEntry Entry { get; private set; }

	public static Sandbox.UI.Label Plain( Sandbox.UI.Panel parent, string kind, string value )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( "", kind ) );
		SetPlain( label, value );
		return label;
	}

	public static void SetPlain( Sandbox.UI.Label label, string value )
	{
		label.Tokenize = false;
		label.IsRich = false;
		label.AddClass( "no-clip-tip" );
		label.Text = value;
	}

	public static SuperuserButton Author( Sandbox.UI.Panel parent, System.Action profile )
	{
		var author = parent.AddChild( new SuperuserButton( "", "ghost module-link registry-author", profile ) );
		SetPlain( author.Caption, "" );
		author.LeadingIcon( "person" );
		return author;
	}

	public static void ShowAuthor( SuperuserButton button, SBRegistryEntry entry )
	{
		button.Text = entry.Author == "" ? entry.Publisher : entry.Author;
		button.SetEnabled( entry.Publisher != "", "" );
	}

	public SBRegistryRow( SBRegistry owner, int index )
	{
		_owner = owner;
		AddClass( "table-row registry-row" );
		SetClass( "alt", index % 2 == 1 );
		var identity = AddChild<Sandbox.UI.Panel>( "table-cell modules-named" );
		_favorite = SuperuserIcons.Add( identity, "star-filled" );
		_favorite.AddClass( "registry-saved" );
		_title = SuperuserText.Clip( Plain( identity, "modules-name no-clip-tip", "" ) );
		_version = SuperuserText.Clip( Plain( identity, "modules-version no-clip-tip", "" ) );
		var publisher = AddChild<Sandbox.UI.Panel>( "table-cell modules-origin" );
		_category = SuperuserTagPill.Add( publisher, "", "", null );
		_category.AcceptsFocus = false;
		System.Action profile = () => _owner.Profile( Entry );
		_author = Author( publisher, profile );
		_author.AddClass( "modules-author" );
		_trust = SuperuserStatusBadge.Add( AddChild<Sandbox.UI.Panel>( "table-cell registry-trust" ), "", "" );
		var rating = AddChild<Sandbox.UI.Panel>( "table-cell registry-rating" );
		_stars = Stars( rating );
		_votes = Plain( rating, "registry-votes", "" );
		_unrated = Plain( rating, "registry-unrated", SuperuserLocale.Text( "Not enough ratings" ) );
		_state = SuperuserStatusBadge.Add( AddChild<Sandbox.UI.Panel>( "table-cell registry-state" ), "", "" );
	}

	public static Sandbox.UI.Panel Stars( Sandbox.UI.Panel parent )
	{
		var stars = parent.AddChild<Sandbox.UI.Panel>( "registry-stars" );
		for ( var i = 0; i < 5; i++ ) SuperuserIcons.Add( stars, "star" );
		return stars;
	}

	public static void SetStars( Sandbox.UI.Panel stars, int value )
	{
		for ( var i = 0; i < 5; i++ )
		{
			var star = stars.GetChild( i, false ) as Sandbox.UI.Label;
			SuperuserIcons.Set( star, i < value ? "star-filled" : "star" );
			star.SetClass( "filled", i < value );
		}
	}

	public void ShowRating()
	{
		_favorite.SetClass( "hidden", !Entry.Favorite );
		_unrated.SetClass( "hidden", Entry.Stars != 0 );
		_stars.SetClass( "hidden", Entry.Stars == 0 );
		_votes.SetClass( "hidden", Entry.Stars == 0 );
		if ( Entry.Stars != 0 )
		{
			SetStars( _stars, Entry.Stars );
			_votes.Text = ((long)Entry.Up + Entry.Down).ToString();
		}
	}

	public static bool Security( JsonObject installed ) => SuperuserMenuHostRows.Bool( installed, "registry" )
		&& SuperuserMenuHostRows.Bool( installed, "security" ) && SBRegistryWire.Digest( SuperuserMenuHostRows.Text( installed, "hash" ) );

	public static string State( SBRegistryEntry entry, JsonObject installed )
	{
		if ( installed is null ) return "Not installed";
		if ( !SuperuserMenuHostRows.Bool( installed, "registry" ) ) return "Local version";
		var pin = SuperuserMenuHostRows.Text( installed, "hash" );
		if ( entry.Hash == pin ) return "Installed";
		var current = SuperuserMenuHostRows.Text( installed, "version" );
		if ( SBRegistryWire.Digest( pin ) && SBRegistryWire.Newer( entry.Version, current ) ) return "Update available";
		if ( SBRegistryWire.Digest( pin ) && SBRegistryWire.Newer( current, entry.Version ) ) return "Older version";
		return "Pin conflict";
	}

	public void Bind( SBRegistryEntry entry, JsonObject installed )
	{
		Entry = entry;
		_title.Text = entry.Title == "" ? entry.Id : entry.Title;
		ShowAuthor( _author, entry );
		_version.Text = "v" + entry.Version;
		ShowRating();
		var tone = entry.Category == "moderation" ? "moderation" : entry.Category == "ui" ? "permissions" : entry.Category == "gameplay" ? "config" : "";
		SuperuserTagPill.Set( _category, SuperuserLocale.Text( entry.CategoryName() ), tone );
		_trust.Set( SuperuserLocale.Text( entry.Verified ? "Verified" : "Community" ), entry.Verified ? "ok" : "muted" );
		var state = State( entry, installed );
		if ( Security( installed ) || entry.Security ) _state.Set( "Security removal", "error" );
		else if ( entry.Removed ) _state.Set( "Withdrawn", "warn" );
		else if ( SuperuserMenuHostRows.Text( installed, "updateError" ) != "" ) _state.Set( "Updates paused", "warn" );
		else if ( SBRegistryWire.Newer( entry.MinSuperuser, SuperuserMenuParts.SuperuserVersion ) ) _state.Set( "Needs v" + entry.MinSuperuser, "warn" );
		else if ( state == "Installed" && SuperuserMenuHostRows.Bool( installed, "follow" ) ) _state.Set( "Auto-updates on", "ok" );
		else _state.Set( SuperuserLocale.Text( state ), state == "Update available" ? "warn" : state == "Installed" ? "ok" : "muted" );
		RemoveClass( "hidden" );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		_owner.Inspect( Entry );
	}
}
