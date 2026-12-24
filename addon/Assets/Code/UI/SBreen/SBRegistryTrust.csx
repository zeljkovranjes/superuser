/// <summary>Account totals follow the listing. Permissions and dependencies always describe the selected release.</summary>
public sealed class SBRegistryTrust : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _summary;
	Sandbox.UI.Label _verdict;
	Sandbox.UI.Label _percent;
	Sandbox.UI.Panel _positive;
	Sandbox.UI.Label _reviews;
	Sandbox.UI.Label _subscribers;
	Sandbox.UI.Label _favorites;
	Sandbox.UI.Panel _facts;
	Sandbox.UI.Label _hint;
	Sandbox.UI.Panel _hover;
	HashSet<string> _installed;
	SBRegistryEntry _entry;
	SBProgram _program;

	public SBRegistryTrust( SBRegistryEntry listing, System.Action reviews )
	{
		AddClass( "registry-trust-column" );
		var scroll = AddChild<Sandbox.UI.Panel>( "registry-trust-scroll superuser-scroll" );
		scroll.CanDragScroll = false;
		SuperuserSectionHeader.Add( scroll, "Trust & Stats" );
		_summary = scroll.AddChild<Sandbox.UI.Panel>( "registry-card registry-summary" );
		_summary.AddEventListener( "onclick", reviews );
		var score = _summary.AddChild<Sandbox.UI.Panel>( "registry-tools" );
		_verdict = SBRegistryRow.Plain( score, "registry-verdict", "" );
		_percent = SBRegistryRow.Plain( score, "registry-percent", "" );
		_positive = _summary.AddChild<Sandbox.UI.Panel>( "registry-ratio" ).AddChild<Sandbox.UI.Panel>( "positive" );
		_reviews = SBRegistryRow.Plain( _summary, "registry-total", "" );
		var strip = scroll.AddChild<Sandbox.UI.Panel>( "registry-metrics" );
		_subscribers = Metric( strip, "Subscribers" );
		_favorites = Metric( strip, "Favorites" );
		Metric( strip, "Last Updated" ).Text = listing.Published == 0 ? "—" : SuperuserUtc.Day( listing.Published / 1000 );
		_facts = scroll.AddChild<Sandbox.UI.Panel>( "registry-facts" );
		_hint = SBRegistryRow.Plain( this, "registry-hint hidden", "" );
	}

	static Sandbox.UI.Label Metric( Sandbox.UI.Panel parent, string title )
	{
		var cell = parent.AddChild<Sandbox.UI.Panel>( "registry-metric" );
		var value = SBRegistryRow.Plain( cell, "metric-value", "" );
		SBRegistryRow.Plain( cell, "metric-caption", title );
		return value;
	}

	public void Totals( SBRegistryEntry listing )
	{
		var votes = (long)listing.Up + listing.Down;
		// Same symmetric prior as the registry's stars. The bar shows the observed split, not synthetic votes.
		var score = 100.0 * (listing.Up + 50.0) / (votes + 100.0);
		var verdict = score >= 95 ? "Overwhelmingly Positive" : score >= 80 ? "Very Positive" : score >= 60 ? "Positive" :
			score >= 40 ? "Mixed" : score >= 20 ? "Negative" : score >= 5 ? "Very Negative" : "Overwhelmingly Negative";
		_verdict.Text = listing.Stars == 0 ? "Not enough ratings" : verdict;
 		_percent.Text = votes == 0 ? "" : Math.Round( score ) + "%";
		_summary.SetClass( "favorable", listing.Stars > 0 && score >= 60 );
		_summary.SetClass( "unfavorable", listing.Stars > 0 && score < 40 );
		_summary.SetClass( "unrated", votes == 0 );
		_positive.Style.Width = Sandbox.UI.Length.Percent( votes == 0 ? 0f : 100f * listing.Up / votes );
		_reviews.Text = listing.Reviews + (listing.Reviews == 1 ? " review" : " reviews") + "  ·  " + votes + (votes == 1 ? " rating" : " ratings");
		_subscribers.Text = listing.Subscribers.ToString();
		_favorites.Text = listing.Favorites.ToString();
	}

	public void Installed( SBProgram program )
	{
		_installed = null;
		if ( program is not null )
		{
			_installed = new HashSet<string>();
			foreach ( var capability in program.Capabilities ) _installed.Add( capability );
		}
		if ( _entry is not null ) Facts( _entry, _program );
	}

	public void Facts( SBRegistryEntry entry, SBProgram program )
	{
		_entry = entry;
		_program = program;
		_hover = null;
		_hint.AddClass( "hidden" );
		_facts.DeleteChildren( true );
		if ( program is not null ) Permissions( program );
		var capabilities = program is null ? entry.Capabilities : program.Capabilities;
		if ( capabilities.Count == 0 ) SBRegistryRow.Plain( _facts, "registry-secondary", "No additional abilities." );
		else Abilities( capabilities, program );
		SuperuserSectionHeader.Add( _facts, "Dependencies" );
		SBRegistryRow.Plain( _facts, "registry-secondary", "Superuser " + entry.MinSuperuser + "+  ·  Server " + SuperuserMenuParts.SuperuserVersion );
		if ( program is not null )
		{
			if ( program.Game != "" ) Dependency( "Game", program.Game );
			if ( program.Requires != "" )
				foreach ( var id in program.Requires.Split( ',' ) ) Dependency( "Module", program.Imports.ContainsKey( id ) ? id + "@" + program.Imports[id] : id );
			foreach ( var ident in program.RequiredAddons.Keys ) Dependency( "Required addon", program.RequiredAddons[ident] + " (" + ident + ")" );
			foreach ( var pin in program.Addons.Keys ) Dependency( program.Addons[pin] ? "Addon" : "Optional", pin );
		}
		SuperuserSectionHeader.Add( _facts, "Tags" );
		var group = _facts.AddChild<Sandbox.UI.Panel>( "registry-tags" );
		SuperuserTagPill.Add( group, entry.CategoryName(), "config", null ).AcceptsFocus = false;
		if ( program is not null )
		{
			if ( program.Commands.Count > 0 ) SuperuserTagPill.Add( group, "Commands", "", null ).AcceptsFocus = false;
			if ( program.Settings.Count > 0 ) SuperuserTagPill.Add( group, "Settings", "", null ).AcceptsFocus = false;
			if ( program.Ui.Count > 0 && entry.Category != "ui" ) SuperuserTagPill.Add( group, "UI", "", null ).AcceptsFocus = false;
		}
		var title = SuperuserSectionHeader.Add( _facts, "Module ID" );
		System.Action copy = () => SuperuserPlayerMenu.Copy( this, "Module ID", entry.Id );
		SuperuserModulesParts.Link( title, "Copy ID", "copy", copy ).AddClass( "registry-copy-id" );
		SBRegistryRow.Plain( _facts, "registry-pin", entry.Id ).Selectable = true;
	}

	public static void SecurityNotice( Sandbox.UI.Panel parent, SBRegistry owner, JsonObject installed, string reason )
	{
		var card = parent.AddChild<Sandbox.UI.Panel>( "registry-security" );
		var words = card.AddChild<Sandbox.UI.Panel>( "security-words" );
		var identity = SuperuserMenuHostRows.Text( installed, "id" ) + " v" + SuperuserMenuHostRows.Text( installed, "version" );
		SBRegistryRow.Plain( words, "security-title", "Removed for security: " + identity );
		SBRegistryRow.Plain( words, "security-reason", reason ).Selectable = true;
		if ( installed.ContainsKey( "enabled" ) && !SuperuserMenuHostRows.Bool( installed, "enabled" ) ) { SuperuserStatusBadge.Add( card, "Disabled", "muted" ); return; }
		SBRegistryRow.Plain( words, "security-reason", "Still enabled on this server." );
		System.Action disable = () => SBRegistryDetail.Disable( owner, installed );
		card.AddChild( new SuperuserButton( "Disable", "destructive", disable ) );
	}

	public static void RemovalNotice( Sandbox.UI.Panel parent, SBRegistryEntry entry, JsonObject installed, SBRegistryDetail detail )
	{
		var owner = detail.Owner;
		var pinned = SuperuserMenuHostRows.Bool( installed, "registry" ) && SuperuserMenuHostRows.Text( installed, "hash" ) == entry.Hash;
		if ( SBRegistryRow.Security( installed ) || pinned && entry.Security )
			SecurityNotice( parent, owner, installed, pinned && entry.Security ? entry.Removal : SuperuserMenuHostRows.Text( installed, "reason" ) );
		if ( entry.Security )
		{
			if ( !pinned ) SBRegistryRow.Plain( parent, "registry-secondary error", "Removed for security: " + entry.Removal );
			return;
		}
		if ( entry.Removed ) SBRegistryRow.Plain( parent, "registry-secondary", "This release is no longer listed. Existing servers can still use its exact hash." );
		if ( detail.PublicCatalog ) return;
		var mine = owner.Listing.Mine && !entry.Removed && !owner.Unlisted;
		if ( !mine && !owner.Admin ) return;
		var actions = parent.AddChild<Sandbox.UI.Panel>( "ui-action-row registry-tools" );
		if ( mine ) RemovalAction( actions, owner, entry, "withdraw", "Withdraw release" );
		if ( owner.Admin ) RemovalAction( actions, owner, entry, "security", "Remove for security" );
	}

	static void RemovalAction( Sandbox.UI.Panel parent, SBRegistry owner, SBRegistryEntry entry, string action, string label )
	{
		System.Action open = () =>
		{
			var input = SBRegistryAction.Request( action, entry.Id );
			input["hash"] = JsonValue.Create( entry.Hash );
			owner.Prompt( input, entry.Title + "  ·  v" + entry.Version );
		};
		parent.AddChild( new SuperuserButton( label, action == "security" ? "destructive" : "secondary", open ) );
	}

	void Permissions( SBProgram program )
	{
		SuperuserSectionHeader.Add( _facts, "Manifest permissions" );
		if ( program.Grants.Count == 0 ) SBRegistryRow.Plain( _facts, "registry-secondary", "None" );
		foreach ( var grant in program.Grants )
			SBRegistryRow.Plain( _facts, "registry-secondary registry-grant", grant + "  ·  " + new SBRegistryAbility( grant ).Explanation );
		if ( program.Commands.Count > 0 )
		{
			SuperuserSectionHeader.Add( _facts, "Command access" );
			foreach ( var command in program.Commands )
			{
				var access = command.Perm;
				if ( command.Immunity ) access += "  ·  immunity check";
				if ( command.Gate != "" ) access += "  ·  when " + command.Gate;
				Dependency( "/" + command.QualifiedName, access );
			}
		}
		if ( program.Permissions.Count == 0 ) return;
		SuperuserSectionHeader.Add( _facts, "Default permission ranks" );
		SBRegistryRow.Plain( _facts, "registry-secondary", "Defaults apply only when a permission is first registered. Existing server grants are kept." );
		foreach ( var key in program.Permissions )
		{
			var rank = program.PermissionRanks is not null && program.PermissionRanks.ContainsKey( key ) ? program.PermissionRanks[key] : "";
			if ( !key.StartsWith( program.Id + "." ) ) rank = "External permission";
			Dependency( key, rank == "" ? "No default grant" : rank );
		}
	}

	void Dependency( string label, string value ) => SBRegistryRow.Plain( _facts, "registry-secondary", label + "  ·  " + value );

	void Abilities( List<string> capabilities, SBProgram program )
	{
		var groups = new Dictionary<int, List<SBRegistryAbility>>();
		foreach ( var value in capabilities )
		{
			var image = false;
			if ( value.StartsWith( "domain:" ) )
			{
				if ( program is not null )
				{
					foreach ( var url in program.Gui.Images )
						if ( "domain:" + SBWebPolicy.DocumentHost( url ) == value ) { image = true; break; }
				}
				else image = capabilities.Contains( "gui.image" ) && !capabilities.Contains( "http.read" ) && !capabilities.Contains( "ui.webview" ) && !capabilities.Contains( "ui.web_view" );
			}
			var ability = new SBRegistryAbility( value, image );
			var index = ability.Group + (ability.Risky ? 0 : SBRegistryAbility.Groups);
			if ( !groups.ContainsKey( index ) ) groups[index] = new List<SBRegistryAbility>();
			groups[index].Add( ability );
		}
		for ( var index = 0; index < 2 * SBRegistryAbility.Groups; index++ )
		{
			if ( !groups.ContainsKey( index ) ) continue;
			var title = SBRegistryAbility.Heading( index % SBRegistryAbility.Groups );
			SuperuserSectionHeader.Add( _facts, index < SBRegistryAbility.Groups ? "Review · " + title : title );
			var tags = _facts.AddChild<Sandbox.UI.Panel>( "registry-tags" );
			foreach ( var ability in groups[index] ) Capability( tags, ability );
		}
	}

	void Capability( Sandbox.UI.Panel group, SBRegistryAbility ability )
	{
		var value = ability.Name;
		var tone = ability.Risky ? "heavy" : SBRegistryEntry.Tone( value );
		var pill = SuperuserTagPill.Add( group, "", tone, null );
		var added = _installed is not null && !_installed.Contains( value );
		var label = ability.Unknown ? ability.Explanation : value;
		SBRegistryRow.SetPlain( pill.GetChild( 0, false ) as Sandbox.UI.Label, added ? "New · " + label : label );
		pill.SetClass( "heavy", tone == "heavy" );
		pill.AcceptsFocus = false;
		// Superuser suppresses native tooltip windows. Keep the explanation above the scrolling card instead.
		System.Action hover = () =>
		{
			_hover = pill;
			SBRegistryRow.SetPlain( _hint, ability.Explanation + "  ·  Turn off: " + ability.Switch );
			_hint.RemoveClass( "hidden" );
			_hint.Style.Top = Sandbox.UI.Length.Pixels( Math.Max( 0f, (pill.Box.Rect.Top - Box.Rect.Top) * ScaleFromScreen - 4f ) );
			_hint.SetClass( "below", (pill.Box.Rect.Top - Box.Rect.Top) * ScaleFromScreen < 108f );
		};
		pill.AddEventListener( "onmouseover", hover );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _hover is null || _hover.HasHovered ) return;
		_hover = null;
		_hint.AddClass( "hidden" );
	}
}
