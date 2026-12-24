/// <summary>One confirmation for the hero, inspectors and bulk actions. Keep the draft intact on rejection.</summary>
public sealed class SBRegistryAction
{
	SBRegistry _owner;
	JsonObject _input;
	string _action;
	SuperuserModal _dialog;
	SuperuserTextField _target;
	SuperuserTextField _reason;
	SuperuserDropdown _role;
	string _currentRole;
	SuperuserSegmented _scope;
	SuperuserSegmented _duration;
	SuperuserButton _cleanup;
	SuperuserButton _cancel;
	SuperuserButton _submit;
	Sandbox.UI.Label _error;
	Sandbox.UI.Label _impact;
	SuperuserButton _check;
	bool _checked;
	bool _preview;
	string _subject;
	bool _required;
	bool _sending;
	bool _valid;
	SuperuserTextField _initialFocus;

	public static JsonObject Request( string action, string target )
	{
		var input = new JsonObject();
		input["action"] = JsonValue.Create( action );
		if ( target != "" ) input["target"] = JsonValue.Create( target );
		return input;
	}

	string Title()
	{
		if ( _input["ids"] is JsonArray ) return _action == "delete" ? "Bulk Delete" : "Bulk Unlist";
		if ( _action == "ban" ) return "Restrict User";
		if ( _action == "unban" ) return "Revoke restriction";
		if ( _action == "role" ) return _input.ContainsKey( "target" ) ? "Change staff role" : "Add Staff";
		if ( _action == "reverse" ) return "Reverse action";
		if ( _action == "dismiss" ) return "Dismiss flag";
		if ( _action == "purge" ) return "Purge permanently";
		if ( _action == "withdraw" ) return "Withdraw release";
		if ( _action == "security" ) return "Remove for security";
		if ( _action == "report" ) return "Report module";
		if ( _action == "approve" ) return "Approve first release";
		if ( _action == "reject" ) return "Reject submission";
		return _action.Substring( 0, 1 ).ToUpperInvariant() + _action.Substring( 1 ) + " module";
	}

	string Effect()
	{
		if ( _action == "delete" ) return "Hide all releases. Servers with an exact hash can still install it. Only a registry admin can restore the listing.";
		if ( _action == "purge" ) return "Permanently remove all releases for security, including exact hashes. This cannot be reversed. Your reason will be public. Installed copies will not be disabled.";
		if ( _action == "security" ) return "Block downloads of this release, even by exact hash. Your reason will be public. Installed copies will not be disabled.";
		if ( _action == "withdraw" ) return "Withdraw only this release. Servers with its exact hash can still install it.";
		if ( _action == "unlist" ) return "Hide from search and browse. Servers with an exact hash can still install it.";
		if ( _action == "relist" ) return "Show in registry search and browse again.";
		if ( _action == "report" ) return "Describe the problem so registry staff can investigate.";
		if ( _action == "approve" ) return "Publish this release now. Future updates to this ID publish automatically after compiler and permission checks.";
		if ( _action == "reject" ) return "Remove this submission without publishing it. The author can submit a new revision for review.";
		if ( _action == "dismiss" ) return "Remove this flag from the queue without changing the module.";
		if ( _action == "unban" ) return "Lift the restriction. Deleted modules will not be restored.";
		if ( _action == "reverse" ) return "Restore the previous state. The original entry and this reversal will remain in the audit log.";
		if ( _action == "verify" ) return "Mark this module as verified in the registry.";
		if ( _action == "unverify" ) return "Remove the verified badge from this module.";
		return "";
	}

	public SBRegistryAction( SBRegistry owner, JsonObject input, string caption, System.Action closed )
	{
		_owner = owner;
		_input = input;
		_action = SuperuserMenuHostRows.Text( input, "action" );
		if ( _action == "security" || _action == "purge" ) _input["security"] = JsonValue.Create( true );
		_required = _action == "delete" || _action == "purge" || _action == "security" || _action == "withdraw" || _action == "ban" || _action == "report" || _action == "reject";
		var name = Title();
		var target = SuperuserMenuHostRows.Text( input, "target" );
		_dialog = SuperuserModal.Open( owner, _action == "ban" && target == "" ? "sheet" : "md", name, "" );
		_dialog.Layer.StyleSheet.Load( SBRegistryModeration.Sheet );
		_dialog.AddClass( "registry-confirm" );
		_dialog.Layer.Closed = closed;
		_dialog.Layer.ScrimCloses = false;
		System.Func<bool> keep = () => _sending;
		_dialog.Layer.KeepOpenOnEscape = keep;
		var body = _dialog.Body;
		if ( target == "" && (_action == "ban" || _action == "role") )
		{
			SuperuserSectionHeader.Add( body, "Registry user" );
			_target = SuperuserSearchInput.Plain( body, "Username or SteamID64", "", 96 );
		}
		else
		{
			if ( caption != "" && caption != target ) SBRegistryRow.Plain( body, "mod-title", caption );
			if ( target != "" && _action != "approve" && _action != "reject" ) SBRegistryRow.Plain( body, "mod-id", target ).Selectable = true;
		}
		if ( _action == "ban" ) Restriction( body );
		else if ( _action == "role" ) Role( body );
		else SBRegistryRow.Plain( body, "mod-copy", Effect() );
		if ( SBRegistryWire.NeedsPreview( _action ) || _action == "ban" )
		{
			var hash = SuperuserMenuHostRows.Text( input, "hash" );
			if ( hash != "" ) SBRegistryRow.Plain( body, "mod-id", "SHA-256 " + hash ).Selectable = true;
			var area = body.AddChild<Sandbox.UI.Panel>( "mod-impact superuser-scroll" );
			area.CanDragScroll = false;
			_impact = SBRegistryRow.Plain( area, "mod-copy", "Checking dependent modules…" );
			_impact.Selectable = true;
			System.Action check = CheckImpact;
			_check = SuperuserModulesParts.Link( body, "Check dependent modules", "reset", check );
			_check.AddClass( "hidden" );
			area.SetClass( "hidden", _action == "ban" );
			_preview = _action != "ban";
		}
		if ( _action != "approve" )
		{
			SuperuserSectionHeader.Add( body, _required ? "Reason (required)" : "Reason (optional)" );
			_reason = SuperuserSearchInput.Plain( body, _action == "ban" ? "Shown to the user and recorded in the audit log" : "Up to 256 characters", "", 256 );
		}
		_error = SBRegistryRow.Plain( body, "mod-copy mod-error hidden", "" );
		System.Action cancel = Close;
		_cancel = _dialog.AddAction( "Cancel", "secondary", cancel );
		System.Action submit = Submit;
		var danger = _action == "ban" || _action == "purge" || _action == "security" || _action == "withdraw" || _action == "delete" || _action == "reverse" || _action == "reject";
		_submit = _dialog.AddAction( _action == "report" ? "Send report" : _action == "role" ? "Apply role" : name, danger ? "destructive danger" : "secondary", submit );
		_submit.SetEnabled( false, "Complete all required fields." );
		Update();
		_initialFocus = _target ?? (_required ? _reason : null);
	}

	void Role( Sandbox.UI.Panel body )
	{
		SuperuserSectionHeader.Add( body, "Registry role" );
		_role = body.AddChild( new SuperuserDropdown() );
		_role.Add( "moderator", "Moderator" );
		_role.Add( "admin", "Admin" );
		if ( _target is null ) _role.Add( "", "Revoke" );
		_currentRole = SuperuserMenuHostRows.Text( _input, "role" );
		_role.Set( _target is null ? _currentRole : "moderator", false );
		SBRegistryRow.Plain( body, "mod-copy", "Staff need a verified SteamID. Admins can also manage staff, verify modules, reverse actions and purge deleted modules." );
	}

	void Restriction( Sandbox.UI.Panel body )
	{
		SuperuserSectionHeader.Add( body, "Restriction scope" );
		_scope = body.AddChild( new SuperuserSegmented() );
		_scope.Add( "publish", "Publish Ban", "", "" );
		_scope.Add( "full", "Full Registry Ban", "", "" );
		var hint = SBRegistryRow.Plain( body, "mod-copy", "" );
		System.Action<string> describe = scope =>
		{
			hint.Text = scope == "full" ? "Blocks browsing, downloading and publishing in the registry." : "Blocks posting new modules and publishing updates. Browsing and downloads remain available.";
		};
		_scope.Changed = describe;
		_scope.Set( SuperuserMenuHostRows.Text( _input, "scope" ) == "full" ? "full" : "publish", true );
		SuperuserSectionHeader.Add( body, "Duration" );
		_duration = body.AddChild( new SuperuserSegmented() );
		_duration.Add( "1", "24h", "", "" );
		_duration.Add( "7", "7d", "", "" );
		_duration.Add( "30", "30d", "", "" );
		_duration.Add( "0", "Permanent", "", "" );
		_duration.Set( "1", false );
		System.Action toggle = () =>
		{
			if ( _sending ) return;
			_cleanup.SetClass( "checked", !_cleanup.HasClass( "checked" ) );
			_checked = false;
			_subject = null;
			_impact.Parent.SetClass( "hidden", !_cleanup.HasClass( "checked" ) );
			_check.SetClass( "hidden", !_cleanup.HasClass( "checked" ) );
			_impact.Text = "This hides all their releases. Exact hashes remain available.";
		};
		_cleanup = SuperuserButton.Checkbox( body, "Also delete all modules published by this user", false, toggle );
		_cleanup.AddClass( "mod-cleanup" );
	}

	string Subject() => _target is null ? SuperuserMenuHostRows.Text( _input, "target" ) : (_target.Text ?? "").Trim();

	void CheckImpact()
	{
		if ( _owner.Pending || !_owner.CanModerate( _input ) ) return;
		_preview = false;
		_checked = false;
		_subject = Subject();
		var query = Request( "dependents", _subject );
		if ( _input["ids"] is JsonArray ) query["ids"] = SuperuserJson.TextArray( SuperuserJson.Texts( _input, "ids", 50, 48, "registry" ) );
		if ( _input.ContainsKey( "hash" ) ) query["hash"] = JsonValue.Create( SuperuserMenuHostRows.Text( _input, "hash" ) );
		if ( _cleanup is not null ) query["cleanup"] = JsonValue.Create( true );
		_impact.Text = "Checking dependent modules…";
		_check.AddClass( "hidden" );
		var requested = _subject;
		System.Action<JsonObject> received = reply =>
		{
			if ( _dialog.Layer.IsClosing || _cleanup is not null && (!_cleanup.HasClass( "checked" ) || Subject() != requested) ) return;
			if ( SuperuserMenuHostRows.Bool( reply, "ok" ) )
			{
				DependentModules( SuperuserJson.Texts( reply, "dependents", 256, 48, "registry" ) );
				if ( SuperuserMenuHostRows.Bool( reply, "dependentsTruncated" ) )
					_impact.Text += "\nShowing the first 256 of " + SuperuserJson.Long( reply, "dependentsTotal", "registry" ) + " dependent modules.";
				if ( SuperuserMenuHostRows.Bool( reply, "dependentsIncomplete" ) )
					_impact.Text += "\nOlder releases have incomplete dependency records. Other modules may also be affected.";
				return;
			}
			_check.RemoveClass( "hidden" );
			_impact.Text = SuperuserMenuHostRows.Text( reply, "error" );
		};
		_owner.ModRequest( query, false, received );
	}

	public void DependentModules( List<string> ids )
	{
		_preview = false;
		_checked = true;
		_check.AddClass( "hidden" );
		_impact.Text = ids.Count == 0 ? "No listed modules depend on this selection." : "Dependent modules (" + ids.Count + "): " + string.Join( ", ", ids );
	}

	// Layout precedes the opening fade. Wait for visibility and for the engine
	// to retain focus on a subsequent frame, then leave keyboard navigation alone.
	void FocusFirstField()
	{
		if ( !_initialFocus.IsVisible ) return;
		foreach ( var child in _dialog.Descendants )
		{
			if ( !child.HasFocus ) continue;
			_initialFocus = null;
			return;
		}
		SuperuserLayer top = null;
		foreach ( var child in _dialog.Layer.Parent.Children )
			if ( child is SuperuserLayer layer && !layer.IsClosing ) top = layer;
		if ( top == _dialog.Layer ) _initialFocus.Focus();
	}

	public void Update()
	{
		if ( _sending || _dialog.Layer.IsClosing ) return;
		if ( _initialFocus is not null ) FocusFirstField();
		var valid = !_owner.Pending && (!_required || !string.IsNullOrWhiteSpace( _reason.Text )) && (_target is null || !string.IsNullOrWhiteSpace( _target.Text ));
		if ( _impact is not null && (_cleanup is null || _cleanup.HasClass( "checked" )) )
		{
			if ( _preview && !_owner.Pending ) CheckImpact();
			if ( _cleanup is not null && _target is not null && Subject() != _subject )
			{
				_subject = Subject();
				_checked = false;
				_impact.Text = "Check which modules depend on this user’s releases.";
				_check.RemoveClass( "hidden" );
				_check.SetEnabled( _subject != "", "Enter a registry user first." );
			}
			if ( !_checked ) valid = false;
		}
		if ( _role is not null && _target is null && _role.Value == _currentRole ) valid = false;
		if ( valid == _valid ) return;
		_valid = valid;
		_submit.SetEnabled( valid, "Choose a change and complete all required fields." );
	}

	void Sending( bool busy )
	{
		_sending = busy;
		_dialog.CloseButton.SetEnabled( !busy, "" );
		_cancel.SetEnabled( !busy, "" );
		_dialog.Body.SetClass( "mod-locked", busy );
		if ( _reason is not null ) _reason.ReadOnly = busy;
		if ( _target is not null ) _target.ReadOnly = busy;
		if ( _role is not null ) _role.SetClass( "disabled", busy );
		if ( _scope is not null ) { _scope.SetClass( "locked", busy ); _duration.SetClass( "locked", busy ); }
		SuperuserLatticeLoader.SetBusy( _submit, busy );
		_valid = false;
		_submit.SetEnabled( false, "" );
		if ( busy ) _dialog.Focus();
		else Update();
	}

	public void Submit()
	{
		Update();
		if ( !_valid || _sending || _dialog.Layer.IsClosing || !SBClient.Allowed( _owner ) || !_owner.CanModerate( _input ) ) return;
		if ( _target is not null ) _input["target"] = JsonValue.Create( _target.Text.Trim() );
		if ( _role is not null ) _input["role"] = JsonValue.Create( _role.Value );
		if ( _scope is not null )
		{
			_input["scope"] = JsonValue.Create( _scope.Value );
			var days = _duration.Value;
			_input["days"] = JsonValue.Create( days == "0" ? 0 : days == "7" ? 7 : days == "30" ? 30 : 1 );
			_input["cleanup"] = JsonValue.Create( _cleanup.HasClass( "checked" ) );
		}
		if ( _reason is not null ) _input["reason"] = JsonValue.Create( (_reason.Text ?? "").Trim() );
		_error.AddClass( "hidden" );
		Sending( true );
		System.Action<JsonObject> done = reply =>
		{
			if ( SuperuserMenuHostRows.Bool( reply, "ok" ) )
			{
				Close();
				_owner.Changed( _action );
				return;
			}
			Sending( false );
			_error.Text = SuperuserMenuHostRows.Text( reply, "error" );
			_error.RemoveClass( "hidden" );
			if ( _reason is not null ) _reason.Focus();
			else _submit.Focus();
		};
		_owner.ModRequest( _input, true, done );
	}

	public void Close()
	{
		if ( _role is not null && _role.IsValid() && _role.IsOpen ) _role.Close();
		_dialog.Close();
	}
}
