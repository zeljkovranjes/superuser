/// <summary>Sticky identity and actions; each tab owns its content and scroll position.</summary>
public sealed class SuperuserRanksDetail : Sandbox.UI.Panel
{
	SuperuserRanksContext _context;
	Sandbox.UI.Panel _swatch;
	Sandbox.UI.Label _title;
	Sandbox.UI.Label _facts;
	SuperuserChip _immunity;
	SuperuserButton _check;
	SuperuserIconButton _duplicate;
	SuperuserIconButton _delete;
	SuperuserSegmented _tabs;
	Sandbox.UI.Panel _nav;
	Sandbox.UI.Panel _permissionsTab;
	Sandbox.UI.Panel _gameplayTab;
	SuperuserRanksGameplay _gameplay;
	SuperuserRanksMembers _members;
	SuperuserRanksPermissions _permissions;
	SuperuserRanksSettings _ownerStyle;
	SuperuserMenuRank _rank;
	SuperuserMenuQuery _query = SuperuserRanksRules.Query( "rank", "", "", 0 );
	int _version = -1;
	int _stamp = -1;
	string _preferred = "permissions";

	public SuperuserRanksDetail( SuperuserRanksContext context )
	{
		_context = context;
		AddClass( "ranks-detail" );
		var head = AddChild<Sandbox.UI.Panel>( "ranks-detail-head" );
		_swatch = head.AddChild<Sandbox.UI.Panel>( "rank-swatch" );
		var words = head.AddChild<Sandbox.UI.Panel>( "role-identity" );
		var row = words.AddChild<Sandbox.UI.Panel>( "role-heading" );
		_title = SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( "", "ranks-title" ) ) );
		_immunity = SuperuserStatusBadge.Add( row, "", "neutral" );
		_facts = SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( "", "ranks-facts" ) ) );
		System.Action duplicate = Duplicate;
		_duplicate = head.AddChild( new SuperuserIconButton( "copy", SuperuserLocale.Text( "Duplicate rank" ), "", duplicate ) );
		SUNetGate.Over( _duplicate, context.Data, "group" );
		System.Action remove = DeleteRole;
		_delete = head.AddChild( new SuperuserIconButton( "delete", SuperuserLocale.Text( "Delete rank" ), "", remove ) );
		_delete.AddClass( "role-remove" );
		SUNetGate.Over( _delete, context.Data, "group" );
		System.Action check = () => SuperuserRanksCheck.Open( this, _context );
		_check = head.AddChild( new SuperuserButton( SuperuserLocale.Text( "Check Access" ), "ghost", check ) );
		_check.AddClass( "role-access" );
		_nav = AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = _nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_permissionsTab = _tabs.Add( "permissions", SuperuserLocale.Text( "Permissions" ), "", "" );
		_gameplayTab = _tabs.Add( "gameplay", SuperuserLocale.Text( "Gameplay" ), "", "" );
		_tabs.Add( "members", SuperuserLocale.Text( "Members" ), "", "" );
		System.Action<string> picked = value => { _preferred = value; ShowTab( value ); };
		_tabs.Changed = picked;
		AddChild( new SBExtensionTabs( "ranks", _nav ) );
		_ownerStyle = AddChild( new SuperuserRanksSettings( context, true ) );
		_ownerStyle.AddClass( "owner-style" );
		_members = AddChild( new SuperuserRanksMembers( context ) );
		_gameplay = AddChild( new SuperuserRanksGameplay( context ) );
		_permissions = AddChild( new SuperuserRanksPermissions( context ) );
	}

	void ShowTab( string tab )
	{
		_tabs.Set( tab, false );
		_members.SetClass( "hidden", tab != "members" );
		_gameplay.SetClass( "hidden", tab != "gameplay" );
		_permissions.SetClass( "hidden", tab != "permissions" );
	}

	bool Editable() => _rank is not null && _rank.Id != SuperuserRanksRules.Owner && SuperuserRanksRules.MayEdit( _context.Data );

	bool OwnerEditable() => _rank is not null && _rank.Id == SuperuserRanksRules.Owner && SuperuserRanksRules.MayEdit( _context.Data );

	void Duplicate()
	{
		if ( Editable() ) SuperuserRanksNew.Open( this, _context, _rank.Id );
	}

	void DeleteRole()
	{
		if ( !Editable() || SuperuserRanksRules.DeleteRefusal( _context.Data, _context.Ranks, _rank ) != "" ) return;
		var id = _rank.Id;
		var name = SuperuserRanksRules.Title( _rank );
		System.Action confirm = () =>
		{
			if ( !Editable() || _rank.Id != id || SuperuserRanksRules.DeleteRefusal( _context.Data, _context.Ranks, _rank ) != "" ) return;
			SuperuserMenuSections.Change( this, "group delete " + id, SuperuserLocale.Text( "Deleted rank" ) + ": " + name, "group restore " + id );
		};
		SuperuserModal.Confirm( this, SuperuserLocale.Text( "Delete rank" ), SuperuserLocale.Text( "Delete this rank and its permissions?" ) + "\n" + name + " (" + id + ")", SuperuserLocale.Text( "Delete" ), confirm );
	}

	public void TakeIn( SuperuserMenuRank rank )
	{
		SetClass( "hidden", rank is null );
		var fresh = _rank is null || rank is null || _rank.Id != rank.Id;
		_rank = rank;
		if ( rank is null ) return;
		if ( fresh ) { _stamp = -1; _version = -1; }
		_query.Key = rank.Id;
		SuperuserRanksRules.Swatch( _swatch, rank );
		_title.Text = SuperuserRanksRules.Title( rank );
		_immunity.Set( SuperuserLocale.Text( "Immunity" ) + " " + rank.Immunity, "neutral" );
		var facts = rank.Id;
		if ( rank.EffectiveImmunity > rank.Immunity ) facts += "   " + SuperuserLocale.Text( "Effective immunity" ) + ": " + rank.EffectiveImmunity;
		if ( rank.Parents.Count > 0 )
		{
			var names = new List<string>();
			foreach ( var parent in rank.Parents ) names.Add( _context.Title( parent ) );
			facts += "   " + SuperuserLocale.Text( "Inherits" ) + ": " + string.Join( ", ", names );
		}
		if ( rank.Id == SuperuserRanksRules.Owner ) facts = SuperuserLocale.Text( "Owners have every Superuser permission." );
		_facts.Text = facts;
		_members.TakeIn( rank, fresh );
		if ( Editable() ) _permissions.TakeIn( rank, fresh );
		if ( OwnerEditable() ) _ownerStyle.TakeIn( rank, fresh );
		RefreshTabs();
	}

	void RefreshTabs()
	{
		var edit = Editable();
		var gameplay = _gameplay.Available( _rank );
		_check.SetClass( "hidden", !_context.Data.Has( SuperuserPermissions.PermissionsExplain ) );
		_duplicate.SetClass( "hidden", !edit );
		_duplicate.SetEnabled( _context.Ranks.Count < SuperuserRanksRules.MostRanks, "" );
		_delete.SetClass( "hidden", !edit );
		_delete.SetEnabled( SuperuserRanksRules.DeleteRefusal( _context.Data, _context.Ranks, _rank ) == "", "" );
		_permissionsTab.SetClass( "hidden", !edit );
		_gameplayTab.SetClass( "hidden", !gameplay );
		_nav.SetClass( "hidden", !edit && !gameplay );
		_ownerStyle.SetClass( "hidden", !OwnerEditable() );
		var tab = _preferred;
		if ( (tab == "permissions" && !edit) || (tab == "gameplay" && !gameplay) ) tab = "members";
		ShowTab( tab );
	}

	public void Pulse()
	{
		if ( _rank is null ) return;
		var data = _context.Data;
		if ( _version != data.Version() )
		{
			_version = data.Version();
			RefreshTabs();
			if ( Editable() )
			{
				var page = data.Page( _query );
				if ( page.State == "ok" && page.Stamp != _stamp && page.Items.Count > 0 && page.Items[0] is SuperuserMenuRank full && full.Id == _rank.Id )
				{
					_stamp = page.Stamp;
					_permissions.TakeDefinition( full );
				}
			}
		}
		if ( OwnerEditable() ) _ownerStyle.Pulse();
		if ( _tabs.Value == "members" ) _members.Pulse();
		else if ( _tabs.Value == "gameplay" ) _gameplay.Pulse( _rank );
		else if ( Editable() ) _permissions.Pulse();
	}

	public bool Back()
	{
		if ( _rank is null ) return false;
		if ( _tabs.Value == "members" ) return _members.Back();
		if ( _tabs.Value == "gameplay" ) return _gameplay.Back();
		return _permissions.Back();
	}
}
