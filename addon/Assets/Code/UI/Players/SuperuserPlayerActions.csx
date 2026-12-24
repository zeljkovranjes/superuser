/// <summary>
/// The Moderation tab's quick actions and the shared reason/duration form for any player entry point.
/// </summary>
public sealed class SuperuserPlayerActions : Sandbox.UI.Panel
{
	const string ReasonsKey = "players/reasons";
	const string LengthKey = "players/length";
	const int MostReasons = 8;
	const int MostReason = 256;
	const int MostActions = 16;
	const string Unknown = "?";

	Sandbox.UI.Panel _controls;
	Sandbox.UI.Panel _punishments;
	Sandbox.UI.Panel _tools;
	SuperuserButton _notesButton;
	SuperuserButton _watchButton;
	Sandbox.UI.Label _watchIcon;
	float _watchCheck;
	List<string> _actions = new List<string>();
	string _steamId = "";
	string _name = "";
	string _actionsText = Unknown;
	bool _canNote;
	bool _canViewNotes;

	public SuperuserPlayerActions()
	{
		AddClass( "player-actions hidden" );
		_controls = Group( SuperuserLocale.Text( "Movement & control" ) );
		_punishments = Group( SuperuserLocale.Text( "Punishments" ) );
		_tools = Group( SuperuserLocale.Text( "Tools" ) );
	}

	Sandbox.UI.Panel Group( string title )
	{
		var block = AddChild<Sandbox.UI.Panel>( "player-action-group" );
		SectionHeader.Add( block, title );
		return block.AddChild<Sandbox.UI.Panel>( "player-action-grid" );
	}

	/// <summary>
	/// Updates the action grid for this player; returns the refused message when no actions may be taken ("" otherwise).
	/// </summary>
	public string Set( string steamId, string name, List<string> actions, string refused, List<SuperuserMenuRecord> restrictions, int notesCount )
	{
		if ( steamId != _steamId ) Clear( steamId );
		_name = name ?? "";
		var list = actions ?? new List<string>();
		var canViewNotes = notesCount >= 0;
		var text = string.Join( ",", list );
		if ( text != _actionsText || _canViewNotes != canViewNotes )
		{
			_actionsText = text;
			_actions = list;
			_canNote = list.Contains( "note" );
			_canViewNotes = canViewNotes;
			Rebuild();
		}
		if ( _canViewNotes )
		{
			_notesButton.Text = SuperuserLocale.Text( "Notes" ) + (notesCount > 0 ? " (" + notesCount + ")" : "");
			_notesButton.Tooltip = SuperuserLocale.Text( "Staff notes" );
		}

		if ( list.Count == 0 && (refused ?? "") != "" )
			return SuperuserLocale.Text( "You can't act on this player" ) + ": " + refused;
		if ( list.Count == 0 )
			return SuperuserLocale.Text( "You can't act on this player" ) + ".";
		return "";
	}

	/// <summary>Clears state for another player.</summary>
	public void Clear( string steamId )
	{
		_steamId = steamId ?? "";
		_name = "";
		_actionsText = Unknown;
		_canNote = false;
		_canViewNotes = false;
		_actions = new List<string>();
		ClearGrid();
		AddClass( "hidden" );
	}

	/// <summary>Only run actions available on the currently loaded profile.</summary>
	public void Arm( string action )
	{
		if ( _actions.Contains( action ) || (action == "note" && _canViewNotes) ) Trigger( action );
	}

	void ClearGrid()
	{
		_controls.DeleteChildren( true );
		_punishments.DeleteChildren( true );
		_tools.DeleteChildren( true );
		_watchButton = null;
		_watchIcon = null;
		_notesButton = null;
	}

	void Rebuild()
	{
		ClearGrid();
		for ( int i = 0; i < _actions.Count && i < MostActions; i++ )
		{
			var action = _actions[i];
			if ( action == "note" ) continue;
			if ( action == "warn" || action == "kick" || action == "ban" || action == "banip" || action == "unban" )
			{
				var kind = action == "warn" ? "warn" : action == "unban" ? "secondary" : "destructive";
				var button = AddButton( _punishments, action, kind );
				if ( action == "warn" ) _punishments.SetChildIndex( button, 0 );
			}
			else if ( action == "screenshot" || action == "screenshots" || action == "acclip" )
			{
				AddButton( _tools, action, "secondary" );
			}
			else
			{
				var control = AddButton( _controls, action, action == "slay" ? "destructive" : "secondary" );
				if ( action == "spectate" ) _controls.SetChildIndex( control, 0 );
				if ( action == "ungag" || action == "unfreeze" ) control.AddClass( "active" );
			}
		}
		if ( _canViewNotes || _canNote ) _notesButton = AddButton( _tools, "note", "secondary" );
		_controls.Parent.SetClass( "hidden", _controls.ChildrenCount == 0 );
		_punishments.Parent.SetClass( "hidden", _punishments.ChildrenCount == 0 );
		_tools.Parent.SetClass( "hidden", _tools.ChildrenCount == 0 );
		SetClass( "hidden", _actions.Count == 0 && !_canViewNotes );
	}

	SuperuserButton AddButton( Sandbox.UI.Panel into, string action, string kind )
	{
		var name = SuperuserPlayersText.ActionName( action );
		var hint = SuperuserPlayersText.ActionHint( action );
		System.Action click = () => { Arm( action ); };
		var button = into.AddChild( new SuperuserButton( name, kind, click ) );
		button.Tooltip = name + (hint != "" ? "\n" + hint : "");
		var icon = SuperuserPlayersText.ActionIcon( action );
		var glyph = SuperuserIcons.Add( button, icon != "" ? icon : "more" );
		button.SetChildIndex( glyph, 0 );
		var why = SuperuserMenuSections.WhyNot( this, action );
		if ( why != "" )
		{
			// In its usual place, but it can't be used on the server shown
			button.SetEnabled( false, SuperuserLocale.Text( why ) );
			return button;
		}
		if ( action == "spectate" )
		{
			_watchButton = button;
			_watchIcon = glyph;
			_watchCheck = 0f;
		}
		return button;
	}

	public override void Tick()
	{
		base.Tick();
		if ( _watchButton is null || RealTime.Now < _watchCheck ) return;
		_watchCheck = RealTime.Now + 0.25f;
		var stop = SuperuserSpectateHud.Watching( _steamId );
		if ( stop == _watchButton.HasClass( "active" ) ) return;
		_watchButton.SetClass( "active", stop );
		SuperuserIcons.Set( _watchIcon, stop ? "eye-off" : "eye" );
		_watchButton.Text = stop ? SuperuserLocale.Text( "Stop spectating" ) : SuperuserPlayersText.ActionName( "spectate" );
		_watchButton.Tooltip = _watchButton.Text + (stop ? "" : "\n" + SuperuserPlayersText.ActionHint( "spectate" ));
	}

	void Trigger( string action )
	{
		if ( SuperuserMenuSections.WhyNot( this, action ) != "" ) return;
		if ( action == "acclip" )
		{
			SuperuserLogActions.Clip( this, _steamId );
			return;
		}
		if ( action == "spectate" )
		{
			SuperuserPlayerMenu.Spectate( this, _steamId );
			return;
		}
		if ( action == "note" && _canViewNotes )
		{
			SuperuserPlayerNotesModal.Open( this, _steamId, _name, _canNote );
			return;
		}
		if ( action == "screenshot" || action == "screenshots" )
		{
			SuperuserPlayerMenu.Shot( this, action, _steamId, "" );
			return;
		}
		if ( action == "freeze" || action == "unfreeze" || action == "respawn" )
		{
			SuperuserMenuSections.Change( this, action + " " + _steamId, "", "" );
			return;
		}
		if ( action == "slay" )
		{
			var target = _steamId;
			var label = SuperuserPlayersText.ActionName( action );
			var title = label + " " + (_name != "" ? _name : target);
			System.Action confirm = () =>
			{
				if ( _steamId == target && _actions.Contains( action ) )
					SuperuserMenuSections.Change( this, action + " " + target, "", "" );
			};
			SuperuserModal.Confirm( this, title, SuperuserPlayersText.ActionHint( action ), label, confirm );
			return;
		}
		if ( SuperuserPlayersText.IsTeleport( action ) )
		{
			SuperuserPlayerMenu.Teleport( this, action, _steamId, _name != "" ? _name : _steamId );
			return;
		}
		if ( action == "unban" || action == "ungag" )
		{
			var line = SuperuserPlayersText.Command( action, _steamId, "", "" );
			SuperuserMenuSections.Change( this, line, "", "" );
			return;
		}
		var id = _steamId;
		System.Func<bool> allowed = () => _steamId == id && _actions.Contains( action );
		OpenForm( this, id, _name, action, allowed, null );
	}

	public static void OpenForm( Sandbox.UI.Panel parent, string target, string name, string action, System.Func<bool> allowed, System.Action<int> submitted )
	{
		var manual = action == "ban" && target == "";
		var who = string.IsNullOrEmpty( name ) ? target : name;
		var title = manual ? SuperuserLocale.Text( "Add Ban" ) : SuperuserPlayersText.ActionName( action ) + " " + who;
		var modal = SuperuserModal.Open( parent, manual ? "md" : "m", title, target );
		modal.StyleSheet.Load( "/Code/UI/Players/SuperuserPlayers.scss" );
		var form = modal.Body.AddChild<Sandbox.UI.Panel>( "player-modal-form" );
		SuperuserTextField steam = null;
		if ( manual )
		{
			form.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Steam ID" ), "player-modal-label" ) );
			steam = SearchInput.Plain( form, SuperuserLocale.Text( "17-digit Steam ID, online or offline" ), "", 32 );
		}
		var takesLength = SuperuserPlayersText.TakesLength( action );
		SuperuserSegmented lengthSeg = null;
		SuperuserTextField customField = null;
		if ( takesLength ) BuildLengthControls( form, out lengthSeg, out customField );
		var scope = SUNetScopeToggle.Add( form, SuperuserMenuSections.Data( parent ), action );

		// Staff who can add a note but not read history must not open the notes list or save private text as a reason.
		var noteOnly = action == "note";
		form.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( noteOnly ? "Note" : "Reason" ) ) ).AddClass( "player-modal-label" );
		var reasonRow = form.AddChild<Sandbox.UI.Panel>( "player-reason-row" );
		var reasonField = reasonRow.AddChild( new SuperuserTextField() );
		reasonField.AddClass( "superuser-field" );
		reasonField.AddClass( "player-reason" );
		reasonField.Placeholder = SuperuserLocale.Text( noteOnly ? "A note for staff: the player isn't told" : "Reason: they see it, and it stays in their history" );
		reasonField.MaxLength = MostReason;
		if ( !noteOnly )
		{
			System.Action recent = () => { ShowRecent( reasonField ); };
			reasonRow.AddChild( new SuperuserIconButton( "restore", SuperuserLocale.Text( "Recent reasons" ), "", recent ) );
		}

		var error = form.AddChild( new Sandbox.UI.Label( "" ) );
		error.AddClass( "player-modal-error hidden" );
		var note = ActionDisclaimer( action, who );
		if ( note != "" ) form.AddChild( new Sandbox.UI.Label( note ) ).AddClass( "player-modal-note" );

		System.Action submit = () =>
		{
			var id = manual ? (steam.Text ?? "").Trim() : target;
			if ( manual && (id.Length != 17 || !SuperuserSteamId.IsValid( id )) )
			{
				steam.Focus();
				ShowError( error, SuperuserLocale.Text( "Enter a valid 17-digit Steam ID." ) );
				return;
			}
			if ( !allowed() ) { ShowError( error, SuperuserLocale.Text( "Player or permissions changed. Check the target and try again." ) ); return; }
			if ( manual )
			{
				var root = SuperuserMenuSections.Root( parent );
				var profile = SuperuserPlayerMenu.Profile( root, id );
				// Unknown offline IDs may have no cached profile. The dispatcher always rechecks rank and limits.
				if ( id == root.Data.SteamId() || (profile is not null && !profile.Actions.Contains( "ban" )) )
				{
					ShowError( error, SuperuserLocale.Text( "You cannot ban this player." ) );
					return;
				}
			}
			SubmitModal( modal, id, action, lengthSeg, customField, reasonField, error, submitted, scope is not null && scope.Value == "here" );
		};
		System.Func<string, bool> enter = button =>
		{
			if ( button != "enter" && button != "pad_enter" ) return false;
			submit();
			return true;
		};
		reasonField.Keys = enter;
		if ( customField is not null ) customField.Keys = enter;

		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		var destructive = action == "ban" || action == "banip" || action == "kick";
		modal.AddAction( SuperuserPlayersText.ActionName( action ), destructive ? "destructive danger" : "primary", submit );
		if ( manual ) { steam.Keys = enter; steam.Focus(); }
		else reasonField.Focus();
	}

	static void BuildLengthControls( Sandbox.UI.Panel form, out SuperuserSegmented lengthSeg, out SuperuserTextField customField )
	{
		form.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Length" ) ) ).AddClass( "player-modal-label" );
		var seg = form.AddChild( new SuperuserSegmented() );
		seg.AddClass( "player-length" );
		var presets = SuperuserPlayersText.Presets.Split( ',' );
		for ( int i = 0; i < presets.Length; i++ )
			seg.Add( presets[i], SuperuserPlayersText.PresetName( presets[i] ), "", "" );
		seg.Add( "custom", SuperuserLocale.Text( "Custom" ), "", SuperuserLocale.Text( "Enter a custom duration like 45m, 3d, 2w" ) );

		var custom = form.AddChild( new SuperuserTextField() );
		custom.AddClass( "superuser-field player-custom-length hidden" );
		custom.Placeholder = SuperuserLocale.Text( "Custom length (e.g. 45m, 6h, 3d, 2w, perm)" );
		custom.MaxLength = 32;

		var saved = SuperuserUiMemory.Get( LengthKey, "1d" );
		var isCustom = saved != "30m" && saved != "2h" && saved != "1d" && saved != "7d" && saved != "perm";
		seg.Set( isCustom ? "custom" : saved, false );
		if ( isCustom )
		{
			custom.Text = saved;
			custom.RemoveClass( "hidden" );
		}
		System.Action<string> picked = value =>
		{
			custom.SetClass( "hidden", value != "custom" );
			if ( value == "custom" ) custom.Focus();
		};
		seg.Changed = picked;
		lengthSeg = seg;
		customField = custom;
	}

	static void SubmitModal( SuperuserModal modal, string target, string action, SuperuserSegmented lengthSeg, SuperuserTextField customField,
		SuperuserTextField reasonField, Sandbox.UI.Label error, System.Action<int> submitted, bool here )
	{
		var reason = (reasonField.Text ?? "").Trim();
		if ( reason == "" )
		{
			reasonField.AddClass( "invalid" );
			reasonField.Focus();
			if ( action != "note" ) ShowError( error, SuperuserLocale.Text( "Type a reason first: they see it, and it stays in their history." ) );
			return;
		}
		reasonField.RemoveClass( "invalid" );

		var length = "";
		if ( lengthSeg is not null )
		{
			length = lengthSeg.Value == "custom" ? (customField.Text ?? "").Trim() : lengthSeg.Value;
			if ( length == "" || SuperuserDuration.Parse( length ) is null )
			{
				customField.AddClass( "invalid" );
				customField.Focus();
				ShowError( error, SuperuserLocale.Text( "Enter a valid duration like 45m, 2h, 3d, 2w or perm." ) );
				return;
			}
			customField.RemoveClass( "invalid" );
			SuperuserUiMemory.Set( LengthKey, length );
		}

		var line = SuperuserPlayersText.Command( action, target, length, SuperuserMenuLines.Quote( reason ) ) + (here ? " " + SUNetScope.HereFlag : "");
		var request = SuperuserMenuSections.Change( modal, line, "", "" );
		if ( request == 0 ) return;
		if ( submitted is not null ) submitted( request );
		if ( action != "note" ) Remember( reason );
		modal.Close();
	}

	static void ShowError( Sandbox.UI.Label error, string text )
	{
		error.Text = text;
		error.RemoveClass( "hidden" );
	}

	static string ActionDisclaimer( string action, string who )
	{
		if ( action == "kick" ) return who + " is disconnected immediately and can join again.";
		if ( action == "banip" ) return "Bans this Steam ID and their network address until lifted.";
		if ( action == "ban" ) return "Bans this Steam ID for the selected duration.";
		return "";
	}

	/// <summary>What is left of a restriction ending at <paramref name="ticks"/>, as a length the host reads ("95m", "perm").</summary>
	public static string Remaining( long ticks )
	{
		if ( ticks <= 0 ) return "perm";
		var minutes = (ticks - System.DateTime.UtcNow.Ticks + 600000000L - 1) / 600000000L;
		return Math.Max( 1L, minutes ) + "m";
	}

	// Your last reasons, newest first (on this machine, superuser/ui.json)
	static List<string> Reasons()
	{
		var kept = SuperuserUiMemory.Get( ReasonsKey, "" );
		var list = new List<string>();
		if ( kept == "" ) return list;
		var parts = kept.Split( '\n' );
		for ( int i = 0; i < parts.Length && list.Count < MostReasons; i++ )
			if ( parts[i].Trim() != "" ) list.Add( parts[i].Trim() );
		return list;
	}

	static void Remember( string reason )
	{
		var list = Reasons();
		list.Remove( reason );
		list.Insert( 0, reason );
		while ( list.Count > MostReasons ) list.RemoveAt( list.Count - 1 );
		SuperuserUiMemory.Set( ReasonsKey, string.Join( "\n", list ) );
	}

	static void ShowRecent( SuperuserTextField targetField )
	{
		var reasons = Reasons();
		var menu = SuperuserContextMenu.OpenAt( targetField, Mouse.Position );
		menu.AddHeading( SuperuserLocale.Text( "Recent reasons" ) );
		if ( reasons.Count == 0 )
		{
			menu.Add( "", SuperuserLocale.Text( "None yet" ), "", false, SuperuserLocale.Text( "Reasons you use are kept here (the last 8)." ), null );
			return;
		}
		for ( int i = 0; i < reasons.Count; i++ )
		{
			var reason = reasons[i];
			System.Action use = () =>
			{
				targetField.Text = reason;
				targetField.RemoveClass( "invalid" );
				targetField.Focus();
			};
			menu.Add( "", reason, "", true, "", use );
		}
	}
}
