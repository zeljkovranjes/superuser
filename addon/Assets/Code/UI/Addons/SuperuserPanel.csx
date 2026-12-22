/// <summary>
/// Addon API. The base class of an addon's own UI, on each player's machine. Derive a sealed class from it, build your
/// controls in <see cref="Build"/>, and name the class when you register a page, a profile tab, a card, a settings
/// panel or a HUD in Start. A page is made each time staff open it and deleted when they leave it, so keep what must last on the
/// server. Everything a player's machine knows can be changed by that player: check requests in OnAsk, not here.
/// </summary>
public class SuperuserPanel : Sandbox.UI.Panel
{
	/// <summary>Your addon's ID.</summary>
	public string Addon { get; private set; } = "";

	/// <summary>On a profile tab: the player whose profile is open. "" elsewhere.</summary>
	public string SteamId { get; private set; } = "";

	bool _built;
	bool _failed;
	bool _hud;
	bool _clicking;

	// Its Build or OnTick runs. Still set with the next frame, s&box cut it off
	bool _calling;

	/// <summary>One of this panel's buttons is being clicked, or a question it asked is being answered.</summary>
	internal void Clicking( bool now ) => _clicking = now;

	/// <summary>Add your controls. Called once, when the panel is in place.</summary>
	public virtual void Build()
	{
	}

	/// <summary>Every frame while the panel shows. Use this and not Tick, so an error in it closes only your panel.</summary>
	public virtual void OnTick()
	{
	}

	internal void Mount( string addon, string steamId, bool hud )
	{
		Addon = addon;
		_hud = hud;
		SteamId = steamId ?? "";
		_built = true;
		_calling = true;
		try { Build(); }
		catch ( Exception e ) { Fail( e.Message ); }
		_calling = false;
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_built || _failed ) return;
		if ( _calling )
		{
			Fail( "it never ended, so s&box cut it off." );
			return;
		}
		_calling = true;
		try { OnTick(); }
		catch ( Exception e ) { Fail( e.Message ); }
		_calling = false;
	}

	internal void Fail( string why )
	{
		if ( _failed ) return;
		_failed = true;
		Log.Warning( $"Superuser: a panel of the addon {Addon} failed: {why}" );
		if ( _hud )
		{
			Delete( true );
			return;
		}
		DeleteChildren( true );
		EmptyState.Add( this, SuperuserLocale.Text( "This part of the addon failed. The console says why." ) );
	}

	// ---- The server

	/// <summary>
	/// Asks one of your routes by its short name (Superuser.Route). <paramref name="answered"/> gets true and the answer, or false and
	/// why not. It isn't called once the panel is gone.
	/// </summary>
	public void Ask( string route, string body, System.Action<bool, string> answered )
	{
		System.Action<bool, string> receive = ( ok, text ) =>
		{
			if ( !IsValid || _failed || answered is null ) return;
			try { answered( ok, text ); }
			catch ( Exception e ) { Fail( e.Message ); }
		};
		Superuser.Ask( Addon + "." + route, body, receive );
	}

	/// <summary>Whether this player holds a permission, for hiding what they can't use. The server checks again. Only in the menu; false on a HUD.</summary>
	public bool Has( string permission )
	{
		var data = SuperuserMenuSections.Data( this );
		return data is not null && data.Has( permission );
	}

	/// <summary>A short notice in the menu, with your addon's name in front. <paramref name="tone"/>: ok, info, warn or error. Not on a HUD.</summary>
	public void Toast( string text, string tone )
	{
		var module = SuperuserModulesRules.Find( SuperuserMenuSections.Data( this ), Addon );
		if ( module is not null ) SuperuserToasts.Show( this, SuperuserAddonMark.Named( module, module.Title ) + " · " + (text ?? ""), tone, "", null );
	}

	/// <summary>Asks before something that can't be undone, marked as your addon's question.</summary>
	public void Confirm( string title, string text, string button, System.Action confirmed )
	{
		var modal = SuperuserModal.Confirm( this, title ?? "", text ?? "", button ?? "", SuperuserAddonMount.Guard( this, confirmed ) );
		var module = SuperuserAddonMark.Of( SuperuserMenuSections.Data( this ), Addon );
		SuperuserAddonMark.Line( modal.Body, module?.Workshop ?? "", string.IsNullOrEmpty( module?.Title ) ? Addon : module.Title );
		modal.Body.SetChildIndex( modal.Body.GetChild( modal.Body.ChildrenCount - 1, false ), 0 );
	}

	/// <summary>
	/// Opens Superuser's form for one of your addon's commands, with <paramref name="values"/> filled in, in the order of
	/// its arguments. Staff see every value and run it themselves, so your OnCommand may use AsCaller(). Call it from a
	/// click on one of this panel's buttons: once for each click, and only in the menu. False when it didn't open: also
	/// when this staff member may not run the command, or with values for a command that takes a secret.
	/// </summary>
	public bool OpenCommand( string command, List<string> values )
	{
		var data = SuperuserMenuSections.Data( this );
		if ( data is null || _failed || !_clicking || data.CommandInfo( command ).Module != Addon ) return false;
		foreach ( var known in data.Commands() )
		{
			if ( known.Name != command ) continue;
			// The form hides what such a command is given: staff couldn't see what they run
			if ( values is not null && values.Count > 0 && SuperuserCommandLine.Sensitive( known ) ) return false;
			_clicking = false;
			return SuperuserCommandForm.Open( this, known, values ?? new List<string>(), null, false ) is not null;
		}
		return false;
	}

	// ---- Superuser's controls, in its theme. Each is added to `parent` (use `this` for the panel itself)

	/// <summary>A column of controls with the menu's spacing.</summary>
	public Sandbox.UI.Panel Column( Sandbox.UI.Panel parent ) => parent.AddChild<Sandbox.UI.Panel>( "sb-stack" );

	/// <summary>A row of controls that wraps when it runs out of room.</summary>
	public Sandbox.UI.Panel Row( Sandbox.UI.Panel parent ) => parent.AddChild<Sandbox.UI.Panel>( "sb-row" );

	/// <summary>A raised box with a title ("" for none). Add to the panel it returns.</summary>
	public Sandbox.UI.Panel Card( Sandbox.UI.Panel parent, string title )
	{
		var card = parent.AddChild<Sandbox.UI.Panel>( "sb-stack sb-card" );
		if ( !string.IsNullOrEmpty( title ) ) SectionHeader.Add( card, title );
		return card;
	}

	/// <summary>A small heading.</summary>
	public Sandbox.UI.Panel Heading( Sandbox.UI.Panel parent, string text ) => SectionHeader.Add( parent, text ?? "" );

	/// <summary>Plain text. Change it with the label's Text.</summary>
	public Sandbox.UI.Label Text( Sandbox.UI.Panel parent, string text )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( text ?? "", "sb-copy" ) );
		label.Tokenize = false;
		return label;
	}

	/// <summary>A label with a value beside it. Returns the value, to change its Text.</summary>
	public Sandbox.UI.Label Stat( Sandbox.UI.Panel parent, string label, string value )
	{
		var text = new Sandbox.UI.Label( value ?? "" );
		text.Tokenize = false;
		parent.AddChild( new MetricStrip() ).AddMetric( label ?? "", text );
		return text;
	}

	/// <summary>A small coloured label. <paramref name="tone"/>: ok, info, warn, error or muted.</summary>
	public Sandbox.UI.Panel Badge( Sandbox.UI.Panel parent, string text, string tone ) => StatusBadge.Add( parent, text ?? "", tone ?? "muted" );

	/// <summary>What to show when there is nothing to list.</summary>
	public Sandbox.UI.Panel Empty( Sandbox.UI.Panel parent, string text ) => EmptyState.Add( parent, text ?? "" );

	/// <summary>A button. <paramref name="style"/>: primary, secondary, ghost or destructive.</summary>
	public SuperuserButton Button( Sandbox.UI.Panel parent, string text, string style, System.Action clicked ) => parent.AddChild( new SuperuserButton( text ?? "", style ?? "secondary", SuperuserAddonMount.Guard( this, clicked ) ) );

	/// <summary>A one-line text field. Read its Text.</summary>
	public SuperuserTextField Field( Sandbox.UI.Panel parent, string placeholder, int maximumLength ) => SearchInput.Plain( parent, placeholder ?? "", "", Math.Clamp( maximumLength, 1, 4096 ) );

	/// <summary>A switch with a label. Read its Value, or change it with Set( on, false ).</summary>
	public SuperuserToggle Toggle( Sandbox.UI.Panel parent, string label, bool on, System.Action<bool> changed )
	{
		var row = Row( parent );
		var toggle = row.AddChild( new SuperuserToggle() );
		Text( row, label );
		toggle.Set( on, false );
		if ( changed is not null ) toggle.Changed = value =>
		{
			try { changed( value ); }
			catch ( Exception e ) { Fail( e.Message ); }
		};
		return toggle;
	}

	/// <summary>A dropdown. Fill it with Add( value, label ), read its Value.</summary>
	public SuperuserDropdown Choice( Sandbox.UI.Panel parent, string placeholder, System.Action<string> changed )
	{
		var choice = parent.AddChild( new SuperuserDropdown() );
		choice.Placeholder = placeholder ?? "";
		if ( changed is not null ) choice.Changed = value =>
		{
			try { changed( value ); }
			catch ( Exception e ) { Fail( e.Message ); }
		};
		return choice;
	}
}
