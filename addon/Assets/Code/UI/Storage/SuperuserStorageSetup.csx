/// <summary>Only a local draft lives in the masked field. The host reports hasKey, never its saved secret.</summary>
public sealed class SuperuserStorageSetup : Sandbox.UI.Panel
{
	const string SetupGuide = "https://github.com/zeljkovranjes/superuser/blob/main/services/storage/cloudflare-d1/README.md";
	SuperuserStorageSection _section;
	SuperuserStorageRemote _remote;
	SuperuserTextField _address;
	SuperuserSecretField _key;
	SuperuserRevealButton _reveal;
	Sandbox.UI.Label _copyIcon;
	SuperuserButton _copy;
	SuperuserButton _generate;
	SuperuserButton _connect;
	Sandbox.UI.Label _hint;
	Sandbox.UI.Label _chevron;
	Sandbox.UI.Panel _guide;
	string _url = "";
	float _copyUntil;
	bool _expanded;

	public void Build( SuperuserStorageSection section, SuperuserStorageRemote remote )
	{
		_section = section;
		_remote = remote;
		AddClass( "storage-setup" );
		AcceptsFocus = true;
		System.Action blur = CancelCopy;
		AddEventListener( "onblur", blur );
		var url = AddChild<Sandbox.UI.Panel>( "storage-field" );
		SuperuserStorageParts.Text( url, "Service URL", "storage-caption" );
		_address = url.AddChild( new SuperuserTextField() );
		_address.AddClass( "superuser-field" );
		_address.Placeholder = "https://storage.example.workers.dev";
		_address.MaxLength = SuperuserRemoteAddress.MaximumLength;
		var row = AddChild<Sandbox.UI.Panel>( "storage-field" );
		SuperuserStorageParts.Text( row, "Access Key", "storage-caption" );
		var reveal = row.AddChild<Sandbox.UI.Panel>( "key-reveal" );
		_key = reveal.AddChild( new SuperuserSecretField() );
		_reveal = reveal.AddChild( new SuperuserRevealButton( _key ) );
		System.Func<bool> canReveal = () => IsVisible && _section.CanRemote();
		_reveal.CanReveal = canReveal;
		_reveal.Tooltip = "";
		System.Action copy = Copy;
		_copy = SuperuserStorageParts.Button( reveal, "", "ghost", copy );
		_copyIcon = SuperuserIcons.Add( _copy, "copy" );
		var actions = AddChild<Sandbox.UI.Panel>( "storage-actions ui-footer" );
		_hint = SuperuserStorageParts.Text( actions, "Hold the eye to reveal a new key.", "storage-hint" );
		System.Action generate = Generate;
		_generate = SuperuserStorageParts.Button( actions, "Generate Access Key", "secondary", generate );
		System.Action connect = Connect;
		_connect = SuperuserStorageParts.Button( actions, "Connect", "secondary", connect );
		System.Action toggle = Toggle;
		var fold = SuperuserStorageParts.Button( this, "Startup setup guide", "ghost storage-fold", toggle );
		_chevron = SuperuserIcons.Add( fold, "chevron-right" );
		fold.SetChildIndex( _chevron, 0 );
		_guide = AddChild<Sandbox.UI.Panel>( "storage-guide hidden" );
		SuperuserStorageParts.Text( _guide, "1. Deploy a compatible service. Set its ACCESS_KEY to the same key you enter here. Generating a key does not change the service.", "storage-hint" );
		SuperuserStorageParts.Text( _guide, "2. Enter the HTTPS service URL and key, then connect. An empty database fills from this server. For an existing copy, review the restore and replace options.", "storage-hint" );
		SuperuserStorageParts.Text( _guide, "3. For unattended startup without an existing remote.cfg, put the URL on line 1 and key on line 2 of superuser/private/remote.txt on the host. Keep it private. The host removes it after successful setup.", "storage-hint" );
		System.Action guide = () => { if ( _section.CanRemote() ) Game.Overlay.OpenUrl( SetupGuide ); };
		SuperuserStorageParts.Button( _guide, "Open deployment guide", "secondary", guide );
	}

	public void Apply( SuperuserStorageRemoteStatus status, bool busy )
	{
		// A periodic status refresh must never replace an edit or put a draft key beside a different host.
		if ( _url != status.Url )
		{
			Forget();
			_url = status.Url;
			_address.Text = _url;
			_address.ClearUndoHistory();
			_address.RemoveClass( "invalid" );
		}
		_key.Placeholder = SuperuserLocale.Text( status.HasKey ? "Saved on host · enter a replacement" : "Enter or generate an access key" );
		_connect.Text = SuperuserLocale.Text( status.HasKey ? "Save & Reconnect" : "Connect" );
		var edit = !busy && !SuperuserStorageRemoteWords.Moving( status ) && status.State != "restart";
		if ( !edit ) Mask();
		_key.ReadOnly = !edit;
		_address.ReadOnly = !edit;
		_key.SetClass( "disabled", !edit );
		_reveal.SetClass( "disabled", !edit );
		_copy.SetEnabled( edit, "" );
		_connect.SetEnabled( edit, "" );
		_generate.SetEnabled( edit, "" );
	}

	void Toggle()
	{
		if ( !_section.CanRemote() ) return;
		_expanded = !_expanded;
		_guide.SetClass( "hidden", !_expanded );
		SuperuserIcons.Set( _chevron, _expanded ? "chevron-down" : "chevron-right" );
	}

	void Generate()
	{
		if ( !_section.CanRemote() || _key.ReadOnly ) return;
		if ( _section.Status.HasKey || _key.Secret != "" )
		{
			System.Action generate = NewKey;
			_section.Confirm( true, "Generate a new access key?", "This replaces the key in this form. The host keeps its current credentials until you save and reconnect.",
				"Changing the service key disconnects every linked server using the old key until its credentials are updated.", "Generate Access Key", generate );
			return;
		}
		NewKey();
	}

	void NewKey()
	{
		if ( !_section.CanRemote() || _key.ReadOnly ) return;
		CancelCopy();
		_key.Fill( SuperuserRemoteKey.Generate() );
		_key.RemoveClass( "invalid" );
		_remote.Result( SuperuserLocale.Text( "New key generated. Copy it to the service before connecting." ), "ok" );
	}

	// Breen can supply a clipboard value only in response to the native copy gesture. No unmasked copy field.
	void Copy()
	{
		if ( !_section.CanRemote() || _key.ReadOnly ) return;
		if ( _key.Secret == "" )
		{
			_remote.Result( SuperuserLocale.Text( "Enter or generate a key first. Saved host keys cannot be copied." ), "error" );
			return;
		}
		Mask();
		Focus();
		_copyUntil = RealTime.Now + 12f;
		_hint.Text = SuperuserLocale.Text( "Press Ctrl+C to copy the key" );
		_hint.AddClass( "ready" );
	}

	public override string GetClipboardValue( bool cut )
	{
		if ( cut || !IsVisible || !HasFocus || RealTime.Now >= _copyUntil || !_section.CanRemote() || _key.ReadOnly || _key.Secret == "" ) return "";
		_hint.Text = SuperuserLocale.Text( "Copied" );
		SuperuserIcons.Set( _copyIcon, "check" );
		_copyUntil = RealTime.Now + 1.5f;
		return _key.Secret;
	}

	public override void Tick()
	{
		base.Tick();
		if ( _copyUntil > 0f && (RealTime.Now >= _copyUntil || !Mouse.Active || !HasFocus) ) CancelCopy();
	}

	void CancelCopy()
	{
		if ( _copyUntil == 0f ) return;
		_copyUntil = 0f;
		SuperuserIcons.Set( _copyIcon, "copy" );
		_hint.Text = SuperuserLocale.Text( "Hold the eye to reveal a new key." );
		_hint.RemoveClass( "ready" );
	}

	public void Mask()
	{
		_key.Reveal( false );
		CancelCopy();
	}

	void Forget()
	{
		CancelCopy();
		_key.Forget();
		_key.RemoveClass( "invalid" );
	}

	public void ClearDraft()
	{
		Forget();
		_url = "";
		_address.Text = "";
		_address.ClearUndoHistory();
		_address.RemoveClass( "invalid" );
	}

	bool Valid()
	{
		if ( !_section.CanRemote() || _key.ReadOnly ) return false;
		var problem = SuperuserRemoteAddress.Problem( _address.Text );
		var keyProblem = SuperuserRemoteAddress.KeyProblem( _key.Secret );
		_address.SetClass( "invalid", problem is not null );
		_key.SetClass( "invalid", keyProblem is not null );
		if ( problem is null && keyProblem is null ) return true;
		_remote.Result( SuperuserLocale.Text( problem ?? keyProblem ), "error" );
		return false;
	}

	void Connect()
	{
		if ( !Valid() ) return;
		Mask();
		var replacing = _section.Status.HasKey;
		var first = replacing ? "Saving replaces the host credentials and clears its queue of unsent changes, even if the connection fails." : "This saves credentials on the host and sends eligible records, including player data, to the service. Use only a trusted service.";
		System.Action submit = Submit;
		_section.Confirm( true, replacing ? "Save & reconnect?" : "Connect remote storage?", first,
			"An empty database is filled from this server. An interrupted upload may resume. Review any existing copy before replacing it.", replacing ? "Save & Reconnect" : "Connect", submit );
	}

	void Submit()
	{
		if ( !Valid() ) return;
		var url = SuperuserRemoteAddress.Tidy( _address.Text );
		_section.Send( "connect", "storage connect " + SuperuserMenuLines.Quote( url ) + " " + SuperuserMenuLines.Quote( _key.Secret ) );
		Forget();
	}
}
