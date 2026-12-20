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

	public SBRegistryTrust( SBRegistryEntry listing, System.Action reviews )
	{
		AddClass( "registry-trust-column" );
		var scroll = AddChild<Sandbox.UI.Panel>( "registry-trust-scroll superuser-scroll" );
		scroll.CanDragScroll = false;
		SectionHeader.Add( scroll, "Trust & Stats" );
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

	public void Facts( SBRegistryEntry entry, SBProgram program )
	{
		_hover = null;
		_hint.AddClass( "hidden" );
		_facts.DeleteChildren( true );
		if ( program is not null ) Permissions( program );
		var capabilities = program is null ? entry.Capabilities : program.Capabilities;
		SectionHeader.Add( _facts, "Compiler-inferred capabilities" );
		if ( capabilities.Count == 0 ) SBRegistryRow.Plain( _facts, "registry-secondary", "None" );
		else
		{
			foreach ( var value in capabilities )
			{
				if ( !value.StartsWith( "domain:" ) ) continue;
				var host = value == "domain:configured" ? "Set by a module setting" : value.Substring( 7 );
				Dependency( "HTTPS host", host );
			}
			var tags = _facts.AddChild<Sandbox.UI.Panel>( "registry-tags" );
			foreach ( var value in capabilities ) if ( !value.StartsWith( "domain:" ) ) Capability( tags, value );
		}
		SectionHeader.Add( _facts, "Dependencies" );
		SBRegistryRow.Plain( _facts, "registry-secondary", "Superuser " + entry.MinSuperuser + "+  ·  Server " + SuperuserMenuParts.SuperuserVersion );
		if ( program is not null )
		{
			if ( program.Game != "" ) Dependency( "Game", program.Game );
			if ( program.Requires != "" )
				foreach ( var id in program.Requires.Split( ',' ) ) Dependency( "Module", program.Imports.ContainsKey( id ) ? id + "@" + program.Imports[id] : id );
			foreach ( var ident in program.RequiredAddons.Keys ) Dependency( "Required addon", program.RequiredAddons[ident] + " (" + ident + ")" );
			foreach ( var pin in program.Addons.Keys ) Dependency( program.Addons[pin] ? "Addon" : "Optional", pin );
		}
		SectionHeader.Add( _facts, "Tags" );
		var group = _facts.AddChild<Sandbox.UI.Panel>( "registry-tags" );
		TagPill.Add( group, entry.CategoryName(), "config", null ).AcceptsFocus = false;
		if ( program is not null )
		{
			if ( program.Commands.Count > 0 ) TagPill.Add( group, "Commands", "", null ).AcceptsFocus = false;
			if ( program.Settings.Count > 0 ) TagPill.Add( group, "Settings", "", null ).AcceptsFocus = false;
			if ( program.Ui.Count > 0 && entry.Category != "ui" ) TagPill.Add( group, "UI", "", null ).AcceptsFocus = false;
		}
		var title = SectionHeader.Add( _facts, "Module ID" );
		System.Action copy = () => SuperuserPlayerMenu.Copy( this, "Module ID", entry.Id );
		SuperuserModulesParts.Link( title, "Copy ID", "copy", copy ).AddClass( "registry-copy-id" );
		SBRegistryRow.Plain( _facts, "registry-pin", entry.Id ).Selectable = true;
	}

	void Permissions( SBProgram program )
	{
		SectionHeader.Add( _facts, "Manifest permissions" );
		if ( program.Grants.Count == 0 ) SBRegistryRow.Plain( _facts, "registry-secondary", "None" );
		foreach ( var grant in program.Grants )
			SBRegistryRow.Plain( _facts, "registry-secondary registry-grant", grant + "  ·  " + Explanation( grant ) );
		if ( program.Commands.Count > 0 )
		{
			SectionHeader.Add( _facts, "Command access" );
			foreach ( var command in program.Commands )
			{
				var access = command.Perm;
				if ( command.Immunity ) access += "  ·  immunity check";
				if ( command.Gate != "" ) access += "  ·  when " + command.Gate;
				Dependency( "/" + command.QualifiedName, access );
			}
		}
		if ( program.Permissions.Count == 0 ) return;
		SectionHeader.Add( _facts, "Default permission ranks" );
		SBRegistryRow.Plain( _facts, "registry-secondary", "Defaults apply only when a permission is first registered. Existing server grants are kept." );
		foreach ( var key in program.Permissions )
		{
			var rank = program.PermissionRanks is not null && program.PermissionRanks.ContainsKey( key ) ? program.PermissionRanks[key] : "";
			if ( !key.StartsWith( program.Id + "." ) ) rank = "External permission";
			Dependency( key, rank == "" ? "No default grant" : rank );
		}
	}

	void Dependency( string label, string value ) => SBRegistryRow.Plain( _facts, "registry-secondary", label + "  ·  " + value );

	static string Explanation( string name )
	{
		if ( name == "storage.kv" ) return "Reads or writes persistent module data.";
		if ( name == "permissions.read" ) return "Checks a player’s permissions.";
		if ( name == "commands.register" ) return "Adds commands to the server.";
		if ( name == "settings.register" ) return "Registers configurable server settings.";
		if ( name == "settings.read" ) return "Reads the module’s configured settings.";
		if ( name == "players.read" ) return "Reads player identities and attributes.";
		if ( name == "chat.read" ) return "Reads chat messages and their senders.";
		if ( name == "console.print" ) return "Writes messages to the module console.";
		if ( name == "bans.create" ) return "Can ban players from the server.";
		if ( name == "http.read" ) return "The server can read trusted HTTPS URLs at startup or by command without player consent.";
		if ( name == "ui.web_view" || name == "ui.webView" || name == "ui.webview" ) return "Players must agree before loading a trusted external page.";
		if ( name.StartsWith( "module:" ) ) return "Imports an exact release of another module.";
		if ( name.StartsWith( "game:" ) ) return "Requires this game integration.";
		if ( name.StartsWith( "addon:" ) ) return "This addon must be active on the host before subscribing or enabling.";
		if ( name.StartsWith( "requires:" ) || name.StartsWith( "optional:" ) ) return "Uses an exported addon feature.";
		if ( name.StartsWith( "exports:" ) ) return "Makes a module hook available to other modules.";
		if ( name.StartsWith( "slot:" ) ) return "Offers a UI slot for module extensions.";
		var colon = name.IndexOf( ':' );
		var spec = SBCatalog.Find( colon < 0 ? name : name.Substring( 0, colon ) );
		if ( spec is not null ) return spec.Signature.Substring( spec.Signature.IndexOf( " - " ) + 3 );
		return "Declared by the release compiler. Inspect its use in Source before installing.";
	}

	void Capability( Sandbox.UI.Panel group, string value )
	{
		var tone = SBRegistryEntry.Tone( value );
		var pill = TagPill.Add( group, "", tone, null );
		SBRegistryRow.SetPlain( pill.GetChild( 0, false ) as Sandbox.UI.Label, value );
		pill.SetClass( "heavy", tone == "heavy" );
		pill.AcceptsFocus = false;
		// Superuser suppresses native tooltip windows. Keep the explanation above the scrolling card instead.
		System.Action hover = () =>
		{
			_hover = pill;
			_hint.Text = value + "  ·  " + Explanation( value );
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
