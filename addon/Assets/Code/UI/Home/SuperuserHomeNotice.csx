/// <summary>A single staff pin. Only the host's pushed value is shown on Home, never an unconfirmed draft.</summary>
public sealed class SuperuserHomeNotice : Sandbox.UI.Panel
{
	Sandbox.UI.Label _text;
	SuperuserButton _edit;
	SuperuserModal _modal;
	SuperuserTextField _field;
	SuperuserButton _clear;
	SuperuserButton _save;
	string _original;
	string _draft;
	int _request;

	public SuperuserHomeNotice()
	{
		AddClass( "home-notice hidden" );
		SuperuserIcons.Add( this, "window-pin" );
		_text = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "home-notice-text" ) ) );
		System.Action edit = Edit;
		_edit = AddChild( new SuperuserButton( SuperuserLocale.Text( "Add note" ), "ghost", edit ) );
	}

	public void Refresh( SuperuserMenuData data )
	{
		var server = data.Server();
		var empty = server.Handoff == "";
		SetClass( "hidden", empty && !server.CanEditHandoff );
		_text.Text = empty ? SuperuserLocale.Text( "Staff handoff" ) : server.Handoff;
		_text.SetClass( "empty", empty );
		_edit.SetClass( "hidden", !server.CanEditHandoff );
		_edit.Text = SuperuserLocale.Text( empty ? "Add note" : "Edit" );
		if ( _modal is null ) return;
		if ( !server.CanEditHandoff )
		{
			_modal.Close();
			return;
		}
		if ( _request != 0 )
		{
			var result = data.Result( _request );
			if ( result is not null && result.State == "pending" ) return;
			_request = 0;
			if ( result is not null && result.State == "ok" )
			{
				_modal.Close();
				return;
			}
			_field.Disabled = false;
			SuperuserLatticeLoader.SetBusy( _save, false );
			if ( _clear is not null ) _clear.SetEnabled( true, "" );
			_draft = null;
		}
		if ( server.Handoff != _original && !_field.Disabled )
		{
			// Don't overwrite a newer pin with a draft opened against the old one.
			_field.Disabled = true;
			_save.SetEnabled( false, "" );
			if ( _clear is not null ) _clear.SetEnabled( false, "" );
			_modal.Body.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "The note changed. Reopen it to edit the latest version." ), "modal-text" ) );
		}
	}

	void Edit()
	{
		var server = SuperuserMenuSections.Data( this ).Server();
		if ( !server.CanEditHandoff || _modal is not null ) return;
		_original = server.Handoff;
		_modal = SuperuserModal.Open( this, "sm", SuperuserLocale.Text( "Staff handoff" ), SuperuserLocale.Text( "Shown on Home to audit readers and note editors." ) );
		_modal.Layer.ScrimCloses = false;
		System.Action closed = Dismiss;
		_modal.Layer.Closed = closed;
		_field = SuperuserSearchInput.Plain( _modal.Body, SuperuserLocale.Text( "Add note" ), "", SuperuserSettingDefinition.MaximumTextLength );
		_field.Text = _original;
		System.Func<string, bool> keys = key =>
		{
			if ( key != "enter" && key != "pad_enter" ) return false;
			Save( false );
			return true;
		};
		_field.Keys = keys;
		if ( _original != "" )
		{
			System.Action clear = () => { Save( true ); };
			_clear = _modal.AddAction( SuperuserLocale.Text( "Clear" ), "destructive", clear );
			_clear.AddClass( "home-notice-clear" );
		}
		System.Action cancel = _modal.Close;
		_modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action save = () => { Save( false ); };
		_save = _modal.AddAction( SuperuserLocale.Text( "Save" ), "primary", save );
		_save.SetEnabled( false, SuperuserLocale.Text( "No change" ) );
		_field.Focus();
	}

	void Dismiss()
	{
		_modal = null;
		_field = null;
		_save = null;
		_clear = null;
		_original = null;
		_draft = null;
		_request = 0;
	}

	public override void Tick()
	{
		base.Tick();
		if ( _field is null || _field.Disabled || _field.Text == _draft ) return;
		_draft = _field.Text;
		var text = (_draft ?? "").Trim();
		_save.SetEnabled( text != "" && text != _original, SuperuserLocale.Text( "No change" ) );
	}

	void Save( bool clear )
	{
		if ( _field is null || _field.Disabled || _request != 0 ) return;
		var server = SuperuserMenuSections.Data( this ).Server();
		if ( !server.CanEditHandoff || server.Handoff != _original ) return;
		var line = "reset " + SuperuserCoreSettings.StaffHandoff;
		if ( !clear )
		{
			var text = (_field.Text ?? "").Trim();
			if ( text == "" || text == _original ) return;
			line = "set " + SuperuserCoreSettings.StaffHandoff + " " + SuperuserMenuLines.Quote( text );
		}
		_request = SuperuserMenuSections.Change( this, line, SuperuserLocale.Text( clear ? "Staff note cleared" : "Staff note saved" ), "" );
		if ( _request == 0 ) return;
		_field.Disabled = true;
		SuperuserLatticeLoader.SetBusy( _save, true );
		_save.SetEnabled( false, "" );
		if ( _clear is not null ) _clear.SetEnabled( false, "" );
	}
}
