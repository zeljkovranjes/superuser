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
	bool _required;
	bool _sending;
	bool _valid;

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
		if ( _action == "report" ) return "Report module";
		if ( _action == "approve" ) return "Approve first release";
		if ( _action == "reject" ) return "Reject submission";
		return _action.Substring( 0, 1 ).ToUpperInvariant() + _action.Substring( 1 ) + " module";
	}

	string Effect()
	{
		if ( _action == "delete" ) return "Removes all versions from the registry. Only a registry admin can reverse this.";
		if ( _action == "purge" ) return "Permanently removes this deleted module and all its releases. This cannot be reversed.";
		if ( _action == "unlist" ) return "Hide from search and browse without deleting any releases.";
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
		_required = _action == "delete" || _action == "purge" || _action == "ban" || _action == "report" || _action == "reject";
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
			SectionHeader.Add( body, "Registry user" );
			_target = SearchInput.Plain( body, "Username or SteamID64", "", 96 );
		}
		else
		{
			if ( caption != "" && caption != target ) SBRegistryRow.Plain( body, "mod-title", caption );
			if ( target != "" && _action != "approve" && _action != "reject" ) SBRegistryRow.Plain( body, "mod-id", target ).Selectable = true;
		}
		if ( _action == "ban" ) Restriction( body );
		else if ( _action == "role" ) Role( body );
		else SBRegistryRow.Plain( body, "mod-copy", Effect() );
		if ( _action != "approve" )
		{
			SectionHeader.Add( body, _required ? "Reason (required)" : "Reason (optional)" );
			_reason = SearchInput.Plain( body, _action == "ban" ? "Shown to the user and recorded in the audit log" : "Up to 256 characters", "", 256 );
		}
		_error = SBRegistryRow.Plain( body, "mod-copy mod-error hidden", "" );
		System.Action cancel = Close;
		_cancel = _dialog.AddAction( "Cancel", "secondary", cancel );
		System.Action submit = Submit;
		var danger = _action == "ban" || _action == "purge" || _action == "delete" || _action == "reverse" || _action == "reject";
		_submit = _dialog.AddAction( _action == "report" ? "Send report" : _action == "role" ? "Apply role" : name, danger ? "destructive danger" : "secondary", submit );
		_submit.SetEnabled( false, "Complete all required fields." );
		Update();
		if ( _target is not null ) _target.Focus();
		else if ( _required ) _reason.Focus();
	}

	void Role( Sandbox.UI.Panel body )
	{
		SectionHeader.Add( body, "Registry role" );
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
		SectionHeader.Add( body, "Restriction scope" );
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
		SectionHeader.Add( body, "Duration" );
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
		};
		_cleanup = SuperuserButton.Checkbox( body, "Also delete all modules published by this user", false, toggle );
		_cleanup.AddClass( "mod-cleanup" );
	}

	public void Update()
	{
		if ( _sending || _dialog.Layer.IsClosing ) return;
		var valid = !_owner.Pending && (!_required || !string.IsNullOrWhiteSpace( _reason.Text )) && (_target is null || !string.IsNullOrWhiteSpace( _target.Text ));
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
		if ( !_valid || _sending || _dialog.Layer.IsClosing || !SBClient.Allowed( _owner ) ) return;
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
