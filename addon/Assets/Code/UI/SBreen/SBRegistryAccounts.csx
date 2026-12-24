/// <summary>Search covers unrestricted accounts too. Account history and the full audit feed share one read-only view.</summary>
public sealed class SBRegistryAccounts : Sandbox.UI.Panel
{
	SBRegistry _owner;
	Sandbox.UI.Panel _selected;
	Sandbox.UI.Panel _inspector;

	public SBRegistryAccounts( SBRegistry owner, JsonArray rows, string view, bool searched )
	{
		_owner = owner;
		if ( view == "audit" )
		{
			AddClass( "mod-column mod-scroll superuser-scroll" );
			SuperuserSectionHeader.Add( this, "Immutable registry audit log  ·  UTC" );
			Audit( this, rows );
			return;
		}
		var users = view == "users";
		AddClass( users ? "mod-split" : "mod-column" );
		var table = AddChild<Sandbox.UI.Panel>( "superuser-table dense mod-table" );
		if ( users )
		{
			table.AddClass( "mod-rail" );
			_inspector = AddChild<Sandbox.UI.Panel>( "mod-inspector" );
		}
		var header = table.AddChild<Sandbox.UI.Panel>( "table-header" );
		SBRegistryModeration.Header( header, "mod-account", users ? searched ? "Matching users" : "Active restrictions" : "Registry staff" );
		SBRegistryModeration.Header( header, "mod-standing", users ? "Scope" : "Role" );
		if ( !users ) SBRegistryModeration.Header( header, "mod-manage", "Manage" );
		var body = table.AddChild<Sandbox.UI.Panel>( "table-body superuser-scroll" );
		for ( int i = 0; i < rows.Count; i++ ) Account( body, rows[i] as JsonObject, i, users );
	}

	static string Text( JsonObject item, string key ) => SuperuserMenuHostRows.Text( item, key );

	static string Slug( JsonObject user )
	{
		var slug = Text( user, "slug" );
		return slug == "" ? Text( user, "steamId" ) : slug;
	}

	static string Name( JsonObject user )
	{
		var name = Text( user, "name" );
		return name == "" ? Slug( user ) : name;
	}

	static void Role( Sandbox.UI.Panel parent, JsonObject user )
	{
		var role = Text( user, "role" );
		if ( role == "admin" || role == "moderator" ) SuperuserStatusBadge.Add( parent, role == "admin" ? "Admin" : "Moderator", "info" );
	}

	static void Scope( Sandbox.UI.Panel parent, JsonObject user )
	{
		var scope = Text( user, "scope" );
		if ( scope == "publish" ) SuperuserStatusBadge.Add( parent, "Publish", "warn" );
		else if ( scope == "full" ) SuperuserStatusBadge.Add( parent, "Full", "error" );
		else SuperuserStatusBadge.Add( parent, "Clear", "ok" );
	}

	void Account( Sandbox.UI.Panel body, JsonObject user, int index, bool users )
	{
		var key = Slug( user );
		var steam = Text( user, "steamId" );
		Sandbox.UI.Panel row = null;
		System.Action open = () =>
		{
			if ( users ) { Inspect( row, key ); return; }
			var input = SBRegistryAction.Request( "role", key );
			input["role"] = JsonValue.Create( Text( user, "role" ) );
			_owner.Prompt( input, Name( user ) );
		};
		row = SBRegistryModeration.Row( body, index, open );
		var account = row.AddChild<Sandbox.UI.Panel>( "table-cell mod-account" );
		SuperuserIcons.Add( account, "person" );
		SBRegistryModeration.Words( account, Name( user ), steam != "" && steam != key ? key + "  ·  " + steam : key );
		var standing = row.AddChild<Sandbox.UI.Panel>( "table-cell mod-standing" );
		if ( users )
		{
			Scope( standing, user );
			if ( index == 0 ) open();
		}
		else
		{
			Role( standing, user );
			var manage = row.AddChild<Sandbox.UI.Panel>( "table-cell mod-manage" );
			var edit = manage.AddChild( new SuperuserButton( "Change role", "secondary", open ) );
			SuperuserIcons.Add( edit, "chevron-down" );
		}
	}

	void Inspect( Sandbox.UI.Panel row, string key )
	{
		if ( _selected is not null ) _selected.RemoveClass( "selected" );
		_selected = row;
		row.AddClass( "selected" );
		_inspector.DeleteChildren( true );
		SuperuserEmptyState.Add( _inspector, "Loading history…" ).Loading( true );
		System.Action<JsonObject> received = reply =>
		{
			_inspector.DeleteChildren( true );
			if ( !SuperuserMenuHostRows.Bool( reply, "ok" ) )
			{
				System.Action retry = () => Inspect( row, key );
				SBRegistryModeration.Error( _inspector, reply, retry );
				return;
			}
			User( reply["user"] as JsonObject, reply["history"] as JsonArray );
		};
		_owner.ModRequest( SBRegistryAction.Request( "user", key ), false, received );
	}

	void User( JsonObject user, JsonArray history )
	{
		var scroll = _inspector.AddChild<Sandbox.UI.Panel>( "mod-column mod-scroll superuser-scroll" );
		var key = Slug( user );
		var steam = Text( user, "steamId" );
		var name = Name( user );
		var scope = Text( user, "scope" );
		SBRegistryRow.Plain( scroll, "mod-title", name );
		SBRegistryRow.Plain( scroll, "mod-id", steam != "" && steam != key ? key + "  ·  " + steam : key ).Selectable = true;
		var details = scroll.AddChild<Sandbox.UI.Panel>( "mod-line" );
		Role( details, user );
		Scope( details, user );
		var count = SuperuserMenuHostRows.Int( user, "modules" );
		SBRegistryRow.Plain( details, "mod-sub", count + (count == 1 ? " published module" : " published modules") );
		if ( scope != "" )
		{
			var expires = SuperuserMenuHostRows.Long( user, "expires" );
			SuperuserSectionHeader.Add( scroll, scope == "full" ? "Full Registry Ban" : "Publish Ban" );
			SBRegistryRow.Plain( scroll, "mod-copy", expires == 0 ? "Permanent" : "Expires " + SuperuserUtc.Text( expires ) + " UTC" );
			SBRegistryRow.Plain( scroll, "mod-copy mod-reason", Text( user, "reason" ) ).Selectable = true;
		}
		SuperuserSectionHeader.Add( scroll, "Moderation history  ·  UTC" );
		if ( history.Count == 0 ) SBRegistryRow.Plain( scroll, "mod-copy", "No previous actions." );
		else Audit( scroll, history );
		var footer = _inspector.AddChild<Sandbox.UI.Panel>( "mod-line mod-footer" );
		System.Action restrict = () =>
		{
			var input = SBRegistryAction.Request( "ban", key );
			if ( scope != "" ) input["scope"] = JsonValue.Create( scope );
			_owner.Prompt( input, scope == "" ? name : name + "\nThis replaces the current restriction." );
		};
		footer.AddChild( new SuperuserButton( scope == "" ? "Restrict User" : "Change restriction", "destructive", restrict ) );
		if ( scope == "" ) return;
		System.Action revoke = () => _owner.Change( "unban", key, name );
		footer.AddChild( new SuperuserButton( "Revoke restriction", "secondary", revoke ) );
	}

	static string Tone( string action )
	{
		if ( action.StartsWith( "DELETE" ) || action.StartsWith( "PURGE" ) || action.StartsWith( "BAN_" ) ) return "error";
		if ( action.StartsWith( "UNLIST" ) || action.StartsWith( "UNVERIFY" ) || action.StartsWith( "REVOKE" ) ) return "warn";
		if ( action.StartsWith( "UNBAN" ) || action.StartsWith( "RELIST" ) || action.StartsWith( "VERIFY" ) ) return "ok";
		return "info";
	}

	void Audit( Sandbox.UI.Panel parent, JsonArray rows )
	{
		for ( int i = 0; i < rows.Count; i++ ) Entry( parent, rows[i] as JsonObject );
	}

	void Entry( Sandbox.UI.Panel parent, JsonObject item )
	{
		var entry = parent.AddChild<Sandbox.UI.Panel>( "mod-event" );
		var line = entry.AddChild<Sandbox.UI.Panel>( "mod-line" );
		var action = Text( item, "action" );
		var target = Text( item, "target" );
		var reason = Text( item, "reason" );
		var time = SuperuserUtc.Text( SuperuserMenuHostRows.Long( item, "time" ) );
		SBRegistryRow.Plain( line, "mod-id", time );
		SBRegistryRow.Plain( line, "mod-name", Text( item, "actor" ) );
		SuperuserStatusBadge.Add( line, action.Replace( "_", " " ), Tone( action ) );
		if ( _owner.Admin && SuperuserMenuHostRows.Bool( item, "reversible" ) )
		{
			System.Action reverse = () => _owner.Change( "reverse", Text( item, "id" ), action + "  ·  " + target + "\n" + time + " UTC" );
			line.AddChild( new SuperuserButton( "Reverse", "ghost mod-reverse", reverse ) );
		}
		SBRegistryRow.Plain( entry, "mod-copy", "Target: " + target ).Selectable = true;
		if ( reason != "" ) SBRegistryRow.Plain( entry, "mod-copy mod-why", reason ).Selectable = true;
	}
}
