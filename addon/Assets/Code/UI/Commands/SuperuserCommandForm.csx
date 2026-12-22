/// <summary>On-demand command runner. The same host request and validation path serves forms, zero-argument actions and recents.</summary>
public sealed class SuperuserCommandForm : Sandbox.UI.Panel
{
	const string StyleSheetPath = "/Code/UI/Commands/SuperuserCommandForm.scss";
	const int MostRows = 200;
	SuperuserMenuRoot _root;
	SuperuserModal _modal;
	SuperuserModal _question;
	SuperuserCommandDescriptor _command;
	List<SuperuserCommandField> _fields = new List<SuperuserCommandField>();
	System.Action<string, List<string>> _executed;
	Sandbox.UI.Label _preview;
	Sandbox.UI.Label _error;
	List<string> _direct;
	List<string> _draft;
	int _access;
	bool _sensitive;
	bool _focusPending;
	bool _closed;

	public string CommandName => _command.Name;
	public bool IsOpen => !_closed && _modal.IsValid() && !_modal.Layer.IsClosing;

	/// <summary>Only an explicit Run asks to send now. A deep link or typed prefill always waits for submission.</summary>
	public static SuperuserCommandForm Open( Sandbox.UI.Panel from, SuperuserCommandDescriptor command, List<string> values,
		System.Action<string, List<string>> executed, bool runNow )
	{
		var root = SuperuserMenuSections.Root( from );
		if ( root is null || !Allowed( root, command ) ) return null;
		List<string> direct = null;
		if ( runNow )
		{
			// Own the snapshot: resolving a typed target to its ID must not mutate recents or a caller's draft.
			direct = values is null ? new List<string>() : values.ToList();
			var problem = Check( root.Data, command, direct );
			if ( problem != "" )
			{
				SuperuserToasts.Show( root, problem, "error", "", null );
				return null;
			}
			if ( !Confirm( root.Data, command, direct ) )
			{
				Send( root, command, direct, executed );
				return null;
			}
		}
		var modal = SuperuserModal.Open( from, runNow || command.Arguments.Count == 0 ? "sm" : "md", command.Name, command.Description );
		StyleRunner( modal );
		var form = modal.Body.AddChild( new SuperuserCommandForm() );
		form.Build( root, modal, command, values, direct, executed );
		return form;
	}

	static void StyleRunner( SuperuserModal modal )
	{
		modal.StyleSheet.Load( StyleSheetPath );
		modal.AddClass( "command-runner" );
		modal.CloseButton.Tooltip = "";
	}

	static bool Allowed( SuperuserMenuRoot root, SuperuserCommandDescriptor command )
	{
		return root.IsOpen && root.Data.Commands().Contains( command ) && SuperuserMenuCommandPages.Allowed( root.Data, command );
	}

	static bool Confirm( SuperuserMenuData data, SuperuserCommandDescriptor command, List<string> values )
	{
		var confirm = data.CommandInfo( command.Name ).Confirm;
		if ( command.Arguments.Count == 0 ) return command.ExecutionPolicy == SuperuserExecutionPolicy.ChangesState || !string.IsNullOrEmpty( confirm );
		return SuperuserCommandLine.CantUndo( command, confirm, values );
	}

	void Build( SuperuserMenuRoot root, SuperuserModal modal, SuperuserCommandDescriptor command, List<string> values,
		List<string> direct, System.Action<string, List<string>> executed )
	{
		_root = root;
		_access = root.Data.LogAccessVersion;
		_modal = modal;
		_command = command;
		_executed = executed;
		_sensitive = SuperuserCommandLine.Sensitive( command );
		_direct = direct;
		AddClass( "command-form" );
		System.Action run = Run;
		System.Action cancel = Close;
		System.Action closed = Closed;
		modal.Layer.Closed = closed;
		Source( root.Data );
		var arguments = command.Arguments;
		var compact = direct is not null || arguments.Count == 0;
		if ( compact )
		{
			if ( _direct is null ) _direct = new List<string>();
			AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Run this command?" ) + Targets( _direct ) ) ).AddClass( "modal-text" );
		}
		else
		{
			for ( int i = 0; i < arguments.Count; i++ )
			{
				var argument = arguments[i];
				var title = SuperuserCommandLine.Title( argument.Name ) + (argument.IsOptional ? "?" : "");
				var row = AddChild( new SuperuserPropertyRow( title, "command" ) );
				row.GetChild( 0, false ).Tooltip = "";
				System.Action changed = Edited;
				var field = new SuperuserCommandField( command.Name, argument, run, changed );
				row.AddControl( field );
				_fields.Add( field );
				System.Action reset = field.Clear;
				row.ResetWith = reset;
				if ( values is not null && i < values.Count ) field.Restore( values[i] );
			}
			_focusPending = true;
		}
		_error = AddChild( new Sandbox.UI.Label( "" ) );
		_error.AddClass( "command-error hidden" );
		_preview = AddChild( new Sandbox.UI.Label( "" ) );
		_preview.AddClass( "command-preview" );
		Edited();
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		var danger = compact && Confirm( root.Data, command, _direct );
		modal.AddAction( SuperuserLocale.Text( "Run" ), danger ? "destructive danger" : "primary", run );
	}

	// Whose command this is, and what it may do with the rights of whoever runs it
	void Source( SuperuserMenuData data )
	{
		var module = SuperuserModulesRules.Find( data, data.CommandInfo( _command.Name ).Module );
		if ( !SuperuserAddonMark.Is( module ) ) return;
		var source = AddChild<Sandbox.UI.Panel>( "external-source" );
		SuperuserAddonMark.Badge( source );
		SuperuserText.Clip( source.AddChild( new Sandbox.UI.Label( module.Title == "" ? module.Id : module.Title, "external-package" ) ) );
		foreach ( var power in SuperuserAddonRules.StaffPowers( module.Declared ) )
			AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( power ) ) ).AddClass( "modal-text" );
	}

	public void Refresh()
	{
		if ( IsOpen && (_access != _root.Data.LogAccessVersion || !Allowed( _root, _command )) ) Close();
	}

	public void Close()
	{
		if ( _question is not null ) _question.Close();
		_modal.Close();
	}

	void Closed()
	{
		_draft = Keep();
		_closed = true;
		for ( int i = 0; i < _fields.Count; i++ ) _fields[i].Close();
	}

	/// <summary>Capture before the layer's outro deletes its controls. Quick runs and credentials never become drafts.</summary>
	public List<string> Keep()
	{
		if ( _direct is not null || _sensitive ) return null;
		if ( _closed ) return _draft;
		return ReadValues();
	}

	List<string> ReadValues()
	{
		var values = new List<string>();
		for ( int i = 0; i < _fields.Count; i++ ) values.Add( _fields[i].Typed() );
		while ( values.Count > 0 && values[values.Count - 1] == "" ) values.RemoveAt( values.Count - 1 );
		return values;
	}

	void Edited()
	{
		if ( _preview is null || _closed ) return;
		_error.AddClass( "hidden" );
		var values = _direct ?? ReadValues();
		_preview.Text = Preview( values );
	}

	string Preview( List<string> values )
	{
		if ( _sensitive && values.Count != 0 ) return _command.Name + "  " + SuperuserLocale.Text( "[arguments hidden]" );
		return SuperuserCommandLine.Build( _command, values );
	}

	string Targets( List<string> values )
	{
		var text = "";
		var arguments = _command.Arguments;
		for ( int i = 0; i < arguments.Count && i < values.Count; i++ )
		{
			if ( arguments[i].Kind != SuperuserArgumentKind.Player ) continue;
			var player = SuperuserLogActions.Online( _root.Data, values[i] );
			if ( player is not null ) text += "\n" + SuperuserCommandLine.Title( arguments[i].Name ) + ": " + player.Name;
		}
		return text;
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_focusPending || !IsOpen || Box.Rect.Width <= 0f ) return;
		_focusPending = false;
		_fields[0].FocusFirst();
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var key = e.Button.ToLowerInvariant();
		if ( key == "enter" || key == "pad_enter" )
		{
			e.StopPropagation = true;
			Run();
			return;
		}
		base.OnButtonTyped( e );
	}

	void Run()
	{
		if ( !IsOpen || (_question is not null && _question.IsValid() && !_question.Layer.IsClosing) ) return;
		var values = _direct ?? ReadValues();
		if ( !Ready( values ) ) return;
		if ( _direct is null && Confirm( _root.Data, _command, values ) )
		{
			System.Action yes = () => { if ( Ready( values ) ) Dispatch( values ); };
			_question = SuperuserModal.Confirm( this, _command.Name + "?", Preview( values ) + Targets( values ) + "\n" + SuperuserLocale.Text( "This can't be undone." ), SuperuserLocale.Text( "Run" ), yes );
			StyleRunner( _question );
			return;
		}
		Dispatch( values );
	}

	bool Ready( List<string> values )
	{
		Refresh();
		if ( !IsOpen ) return false;
		var problem = Check( _root.Data, _command, values );
		if ( problem == "" ) return true;
		_error.Text = problem;
		_error.RemoveClass( "hidden" );
		for ( int i = 0; i < _fields.Count; i++ )
		{
			var field = _fields[i];
			var invalid = problem.Contains( "'" + field.Argument.Name + "'" );
			field.SetClass( "invalid", invalid );
			if ( invalid ) field.FocusFirst();
		}
		return false;
	}

	static string Check( SuperuserMenuData data, SuperuserCommandDescriptor command, List<string> values )
	{
		var arguments = command.Arguments;
		if ( values.Count > arguments.Count ) return "Too many arguments. Usage: " + command.Syntax();
		var candidates = new List<SuperuserPlayerCandidate>();
		var players = data.Players();
		for ( int i = 0; i < values.Count && i < arguments.Count; i++ )
		{
			if ( values[i] == "" ) return "Fill in '" + arguments[i].Name + "' first.";
			if ( arguments[i].Kind != SuperuserArgumentKind.Player || candidates.Count != 0 ) continue;
			for ( int j = 0; j < players.Count && j < SuperuserArgumentParser.MaximumOnlinePlayers; j++ )
				if ( players[j].Online ) candidates.Add( new SuperuserPlayerCandidate( players[j].SteamId, players[j].Name ) );
		}
		var parsed = SuperuserArgumentParser.Parse( command, values, candidates );
		if ( !parsed.IsSuccess ) return parsed.Error;
		var resolved = false;
		for ( int i = 0; i < values.Count && i < arguments.Count; i++ )
		{
			var argument = arguments[i];
			if ( argument.Kind != SuperuserArgumentKind.Player ) continue;
			var id = parsed.Arguments.Player( argument.Name );
			var refusal = SuperuserCommandField.Refusal( argument, data, id, SuperuserLogActions.Online( data, id ) );
			if ( refusal != "" ) return "'" + argument.Name + "': " + refusal;
			if ( values[i] == id ) continue;
			values[i] = id;
			resolved = true;
		}
		// A numeric Steam ID can itself be another player's name. Validate the exact tokens the host will see.
		if ( resolved ) return SuperuserArgumentParser.Parse( command, values, candidates ).Error ?? "";
		return "";
	}

	void Dispatch( List<string> values )
	{
		if ( Send( _root, _command, values, _executed ) ) Close();
	}

	// Root owns pending requests and the host's feedback, even if this layer or the section has since gone away.
	static bool Send( SuperuserMenuRoot root, SuperuserCommandDescriptor command, List<string> values, System.Action<string, List<string>> executed )
	{
		var line = SuperuserCommandLine.Build( command, values );
		var request = root.Change( line, "", "" );
		if ( request == 0 ) return false;
		var access = root.Data.LogAccessVersion;
		var result = root.Data.Result( request );
		System.Action success = () =>
		{
			if ( access != root.Data.LogAccessVersion || !root.Data.Commands().Contains( command ) || !SuperuserMenuCommandPages.Allowed( root.Data, command ) ) return;
			if ( !SuperuserCommandLine.Sensitive( command ) && executed is not null ) executed( line, values );
			if ( root.IsOpen && result.Columns is not null && result.Columns.Count > 0 ) ShowTable( root, command, result );
		};
		result.OnSuccess = success;
		return true;
	}

	static void ShowTable( SuperuserMenuRoot root, SuperuserCommandDescriptor command, SuperuserMenuResult result )
	{
		var modal = SuperuserModal.Open( root, "lg", command.Name, command.Description );
		StyleRunner( modal );
		var listing = modal.Body.AddChild<Sandbox.UI.Panel>( "command-table" );
		var table = listing.AddChild( new SuperuserTable() );
		table.Empty = SuperuserLocale.Text( "Nothing to list." );
		var columns = Math.Min( result.Columns.Count, SuperuserUiLimits.MostColumns );
		table.Style.MinWidth = Sandbox.UI.Length.Pixels( 96f * columns );
		for ( int c = 0; c < columns; c++ )
		{
			if ( NamesPlayers( result.Rows, c ) ) table.AddPlayerColumn( result.Columns[c], c == 0 ? 0f : 160f, true );
			else table.AddColumn( result.Columns[c], c == 0 ? 0f : 120f, true, false );
		}
		var rows = result.Rows ?? new List<SuperuserTableRow>();
		table.SetRows( rows.Count > MostRows ? rows.Take( MostRows ).ToList() : rows );
	}

	static bool NamesPlayers( List<SuperuserTableRow> rows, int column )
	{
		if ( rows is null ) return false;
		for ( int i = 0; i < rows.Count && i < MostRows; i++ )
			if ( rows[i] is not null && rows[i].SteamIdAt( column ) != "" ) return true;
		return false;
	}
}
