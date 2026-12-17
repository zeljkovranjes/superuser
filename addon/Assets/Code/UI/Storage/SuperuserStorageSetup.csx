/// <summary>
/// Setting up remote storage, in three numbered steps that each hold their control: 1 make an access key (shown in a
/// field to select and copy), 2 start a storage service, 3 the service's address and the key (hidden as typed, with
/// Show/Hide), then Connect. The address and key are checked here first; once the host took them the key is emptied
/// everywhere on this side.
/// </summary>
public sealed class SuperuserStorageSetup
{
	const string AddressExample = "https://storage.example.workers.dev";

	SuperuserStorageRemote _remote;
	Sandbox.UI.Panel _root;
	Sandbox.UI.Panel _generated;
	Sandbox.UI.TextEntry _generatedKey;
	SuperuserTextField _address;
	SuperuserSecretField _key;
	SuperuserButton _show;
	SuperuserButton _connect;

	/// <summary>The steps' panel, for the card to show or hide.</summary>
	public Sandbox.UI.Panel Root => _root;

	public void Build( Sandbox.UI.Panel parent, SuperuserStorageRemote remote )
	{
		_remote = remote;
		_root = parent.AddChild<Sandbox.UI.Panel>( "storage-steps" );
		var first = Step( "1", "Make an access key" );
		System.Action generate = Generate;
		var row = first.AddChild<Sandbox.UI.Panel>( "storage-row" );
		row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Generate key" ), "secondary", generate ) );
		_generated = first.AddChild<Sandbox.UI.Panel>( "storage-generated hidden" );
		var keyRow = _generated.AddChild<Sandbox.UI.Panel>( "storage-row" );
		_generatedKey = keyRow.AddChild( new Sandbox.UI.TextEntry() );
		_generatedKey.AddClass( "superuser-field" );
		_generatedKey.AddClass( "storage-generated-key" );
		_generatedKey.ReadOnly = true;
		System.Action select = SelectKey;
		keyRow.AddChild( new SuperuserIconButton( "copy", SuperuserLocale.Text( "Select the key to copy it" ), "", select ) );
		SuperuserStorageParts.Text( _generated, "Press Ctrl+C to copy it. Give it to your service as its ACCESS_KEY.", "storage-hint" );

		var second = Step( "2", "Start your storage service" );
		SuperuserStorageParts.Text( second, "Use Deploy to Cloudflare in the Superuser README, or run your own service.", "storage-hint" );

		var third = Step( "3", "Connect to it" );
		BuildConnect( third );
	}

	// A numbered step: its number, then a column with its title and whatever the step holds (returned)
	Sandbox.UI.Panel Step( string number, string title )
	{
		var step = _root.AddChild<Sandbox.UI.Panel>( "storage-step" );
		step.AddChild( new Sandbox.UI.Label( number ) ).AddClass( "storage-step-number" );
		var column = step.AddChild<Sandbox.UI.Panel>( "storage-step-body" );
		SuperuserStorageParts.Text( column, title, "storage-step-title" );
		return column;
	}

	void BuildConnect( Sandbox.UI.Panel step )
	{
		_address = step.AddChild( new SuperuserTextField() );
		_address.AddClass( "superuser-field" );
		_address.AddClass( "storage-address" );
		_address.Placeholder = AddressExample;
		_address.MaxLength = SuperuserRemoteAddress.MaximumLength;
		var row = step.AddChild<Sandbox.UI.Panel>( "storage-row" );
		_key = row.AddChild( new SuperuserSecretField() );
		_key.AddClass( "storage-key" );
		_key.Placeholder = SuperuserLocale.Text( "Access key" );
		System.Action toggle = Toggle;
		_show = row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Show" ), "ghost", toggle ) );
		_show.AddClass( "storage-show" );
		System.Action connect = Connect;
		_connect = row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Connect" ), "primary", connect ) );
	}

	/// <summary>Enables Connect, or disables it while a request waits.</summary>
	public void Enable( bool enabled, string why )
	{
		_connect.SetEnabled( enabled, why );
	}

	/// <summary>The host has the key now: nothing on this side keeps it.</summary>
	public void Forget()
	{
		_key.Reveal( false );
		_key.Forget();
		_key.SetClass( "invalid", false );
		_show.Text = SuperuserLocale.Text( "Show" );
		_generatedKey.Text = "";
		_generatedKey.ClearUndoHistory();
		_generated.SetClass( "hidden", true );
	}

	void Toggle()
	{
		_key.Reveal( !_key.IsRevealed );
		_show.Text = SuperuserLocale.Text( _key.IsRevealed ? "Hide" : "Show" );
	}

	void Generate()
	{
		var key = SuperuserRemoteKey.Generate();
		_key.Fill( key );
		_key.SetClass( "invalid", false );
		_generatedKey.Text = key;
		_generatedKey.ClearUndoHistory();
		_generated.SetClass( "hidden", false );
		SelectKey();
	}

	// As the player menu's Copy: the key selected in its field, ready for Ctrl+C (scripts can't reach the clipboard)
	void SelectKey()
	{
		var text = _generatedKey.Text ?? "";
		if ( text == "" ) return;
		_generatedKey.Focus();
		var label = _generatedKey.Children.OfType<Sandbox.UI.Label>().FirstOrDefault();
		if ( label is not null ) label.SetSelection( 0, text.Length );
	}

	void Connect()
	{
		var address = (_address.Text ?? "").Trim();
		var key = _key.Secret;
		var problem = SuperuserRemoteAddress.Problem( address );
		var keyProblem = problem is null ? SuperuserRemoteAddress.KeyProblem( key ) : null;
		_address.SetClass( "invalid", problem is not null );
		_key.SetClass( "invalid", keyProblem is not null );
		if ( problem is not null || keyProblem is not null )
		{
			_remote.Say( SuperuserLocale.Text( problem ?? keyProblem ) );
			return;
		}
		_remote.Send( "connect", "storage connect " + SuperuserMenuLines.Quote( address ) + " " + SuperuserMenuLines.Quote( key ) );
	}
}
