/// <summary>Local layout workspace for the sBreen host. Only validated snapshots reach the simulator or session.</summary>
public sealed class SBLayoutEditor : Sandbox.UI.Panel
{
	SBLayoutSession _session;
	SBScoreboardLayout _draft;
	SBLayoutEditorInspector _inspector;
	SBLayoutEditorSource _source;
	SBScoreboard _simulation;
	Sandbox.UI.Panel _stage, _workbench, _editors;
	Sandbox.UI.Label _notice, _state;
	SuperuserDropdown _presets;
	SuperuserSegmented _tabs;
	SuperuserIconButton _save, _delete, _export, _expand;
	SuperuserIconButton _apply;
	SuperuserModal _dialog;
	string _initial, _origin, _wire;
	string _selected = "";
	string _pendingName, _pendingWire;
	string _message = "";
	bool _pending, _narrow, _expanded;
	float _due;
	int _count = 12;
	public string Error { get; private set; } = "";

	public static void Mount( Sandbox.UI.Panel parent, SBLayoutSession session )
	{
		var editor = parent.AddChild( new SBLayoutEditor() );
		editor.StartSession( session );
	}

	void StartSession( SBLayoutSession session )
	{
		_session = session;
		AddClass( "sb-layout-editor" );
		StyleSheet.Load( "/Code/UI/SBreen/SBLayoutEditor.scss" );
		BuildToolbar();
		_workbench = AddChild<Sandbox.UI.Panel>( "layout-workbench" );
		_editors = _workbench.AddChild<Sandbox.UI.Panel>( "layout-editors" );
		_tabs = _editors.AddChild<Sandbox.UI.Panel>( "ui-nav" ).AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_tabs.Add( "visual", SuperuserLocale.Text( "Visual" ), "", "" );
		_tabs.Add( "HTML", "HTML", "", SuperuserLocale.Text( "Template" ) );
		_tabs.Add( "CSS", "CSS", "", SuperuserLocale.Text( "Styles" ) );
		_tabs.Set( "visual", false );
		System.Action<string> tab = SelectTab;
		_tabs.Changed = tab;
		_inspector = _editors.AddChild( new SBLayoutEditorInspector( this ) );
		BuildStage();
		_notice = AddChild( new Sandbox.UI.Label( "", "layout-notice" ) );
		_notice.Tokenize = false;
		_notice.IsRich = false;
		var foot = AddChild<Sandbox.UI.Panel>( "layout-footer" );
		_state = SuperuserText.Clip( foot.AddChild( new Sandbox.UI.Label( "", "layout-state" ) ) );
		System.Action reset = () => { Replace( _session.Initial, "" ); };
		foot.AddChild( new SuperuserButton( SuperuserLocale.Text( "Reset" ), "ghost", reset ) );
		System.Action apply = ApplyDraft;
		_apply = SuperuserIconButton.Confirm( foot, "Apply", apply );
		System.Action changed = HostChanged;
		session.Changed = changed;
		_initial = session.Initial.Encode();
		Populate();
		LoadDraft( session.Initial, "" );
	}

	void BuildToolbar()
	{
		var tools = AddChild<Sandbox.UI.Panel>( "layout-toolbar" );
		_presets = tools.AddChild( new SuperuserDropdown() );
		System.Action<string> load = name =>
		{
			_presets.Set( _selected, false );
			if ( name == "" ) Replace( _session.Initial, "" );
			else Replace( _session.Presets[name], name );
		};
		_presets.Changed = load;
		var actions = tools.AddChild<Sandbox.UI.Panel>( "layout-tools" );
		System.Action save = SavePreset;
		_save = actions.AddChild( new SuperuserIconButton( "star", SuperuserLocale.Text( "Save as preset" ), "", save ) );
		System.Action remove = DeletePreset;
		_delete = actions.AddChild( new SuperuserIconButton( "delete", SuperuserLocale.Text( "Delete preset" ), "", remove ) );
		System.Action import = () => { Transfer( false ); };
		actions.AddChild( new SuperuserIconButton( "upload", SuperuserLocale.Text( "Import layout" ), "", import ) );
		System.Action export = () => { Transfer( true ); };
		_export = actions.AddChild( new SuperuserIconButton( "download", SuperuserLocale.Text( "Export layout" ), "", export ) );
	}

	void BuildStage()
	{
		var preview = _workbench.AddChild<Sandbox.UI.Panel>( "layout-preview" );
		var bar = preview.AddChild<Sandbox.UI.Panel>( "layout-sim-bar" );
		var heading = SuperuserSectionHeader.Add( bar, SuperuserLocale.Text( "Simulator" ) );
		heading.SetChildIndex( SuperuserIcons.Add( heading, "eye" ), 0 );
		var tools = bar.AddChild<Sandbox.UI.Panel>( "layout-tools" );
		var players = tools.AddChild( new SuperuserDropdown() );
		foreach ( var n in new int[] { 0, 12, 64, 128 } ) players.Add( n.ToString(), n + " " + SuperuserLocale.Text( "players" ) );
		players.Set( _count.ToString(), false );
		System.Action<string> select = value =>
		{
			var next = (int)SuperuserArgumentParser.ReadInteger( value );
			if ( _count == next ) return;
			_count = next;
			Simulate( _simulation.Layout );
		};
		players.Changed = select;
		SuperuserIconButton narrow = null;
		System.Action phone = () => { narrow.Active = !narrow.Active; _stage.SetClass( "layout-phone", narrow.Active ); };
		narrow = tools.AddChild( new SuperuserIconButton( "frame", SuperuserLocale.Text( "Preview at 360 px" ), "", phone ) );
		System.Action expand = () =>
		{
			_expanded = !_expanded;
			_editors.SetClass( "layout-hidden", _expanded );
			_expand.SetIcon( _expanded ? "window-restore" : "window-maximize" );
			_expand.Rename( SuperuserLocale.Text( _expanded ? "Show inspector" : "Expand simulator" ) );
		};
		_expand = tools.AddChild( new SuperuserIconButton( "window-maximize", SuperuserLocale.Text( "Expand simulator" ), "", expand ) );
		var canvas = preview.AddChild<Sandbox.UI.Panel>( "layout-canvas" );
		_stage = canvas.AddChild<Sandbox.UI.Panel>( "layout-stage" );
		preview.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Sample players only. Row actions are disabled." ), "layout-help" ) );
	}

	void SelectTab( string tab )
	{
		Flush();
		var visual = tab == "visual";
		_inspector.SetClass( "layout-hidden", !visual );
		SetClass( "layout-coding", !visual );
		if ( !visual && _source is null )
		{
			_source = _editors.AddChild( new SBLayoutEditorSource( this ) );
			_source.ReadDraft( _draft );
		}
		if ( _source is not null ) _source.SetClass( "layout-hidden", visual );
		if ( !visual ) _source.SelectSource( tab );
		Status();
	}

	void Populate()
	{
		_presets.ClearChoices();
		_presets.Add( "", SuperuserLocale.Text( "Current layout" ) );
		_presets.AddGroup( SuperuserLocale.Text( "Built-in presets" ) );
		foreach ( var name in _session.Presets.Keys ) if ( _session.Builtins.Contains( name ) ) _presets.Add( name, name );
		_presets.AddGroup( SuperuserLocale.Text( "Saved presets" ) );
		foreach ( var name in _session.Presets.Keys ) if ( !_session.Builtins.Contains( name ) ) _presets.Add( name, name );
		if ( !_session.Presets.ContainsKey( _selected ) ) _selected = "";
		_presets.Set( _selected, false );
	}

	void Replace( SBScoreboardLayout layout, string selected )
	{
		Flush();
		if ( Error == "" && _wire == _origin ) { LoadDraft( layout, selected ); return; }
		System.Action replace = () => { if ( IsValid && !IsDeleting ) LoadDraft( layout, selected ); };
		_dialog = SuperuserModal.Confirm( this, SuperuserLocale.Text( "Replace draft?" ), SuperuserLocale.Text( "Unsaved edits, including HTML and CSS, will be lost." ), SuperuserLocale.Text( "Replace" ), replace );
	}

	void LoadDraft( SBScoreboardLayout layout, string selected )
	{
		_selected = selected;
		_presets.Set( selected, false );
		_draft = layout.Copy();
		_inspector.ReadDraft( _draft );
		if ( _source is not null ) _source.ReadDraft( _draft );
		Edited( false );
		Flush();
		_origin = _wire;
		if ( _tabs.Value != "visual" ) _source.SelectSource( _tabs.Value );
	}

	public void Edited( bool visual )
	{
		if ( visual && _draft.Theme != "custom" )
		{
			_draft.Theme = "custom";
			_inspector.ShowTheme();
		}
		_message = "";
		// Throttle rather than debounce continuous drags. The stage stays live without rebuilding on every event.
		if ( !_pending ) _due = RealTime.Now + (_count >= 64 ? 0.20f : 0.10f);
		_pending = true;
	}

	void ReadInputs()
	{
		_inspector.Pull();
		if ( _source is not null ) _source.Pull();
	}

	// Actions can arrive on the same frame as the last edit. Never submit the previous valid snapshot by accident.
	public void Flush()
	{
		ReadInputs();
		if ( !_pending ) return;
		_pending = false;
		Error = "";
		string wire;
		try { wire = _draft.Encode(); }
		catch ( Exception e ) { Error = e.Message; Status(); return; }
		if ( _wire != wire ) Simulate( _draft );
		_wire = wire;
		Status();
	}

	void Simulate( SBScoreboardLayout layout )
	{
		var previous = _simulation;
		_stage.Style.BackgroundColor = Color.Black.WithAlpha( layout.Dim / 100f );
		_simulation = SBScoreboard.Simulate( _stage, layout, _count );
		if ( previous is null ) return;
		_simulation.ResumePreview( previous );
		previous.Delete( true );
	}

	void Status()
	{
		var busy = _session.Busy;
		var valid = Error == "";
		var problem = valid ? _message : Error;
		var tip = _tabs.Value == "HTML" ? "Use one <rows> with one row. Its columns slot follows the visual editor."
			: _tabs.Value == "CSS" ? "Style the HTML template with element or .class selectors."
			: "Drag numbers or click to type. Appearance edits switch to Custom.";
		_notice.Text = problem == "" ? SuperuserLocale.Text( tip ) : problem;
		_notice.SetClass( "error", problem != "" );
		var dirty = !valid || _wire != _initial;
		_state.Text = SuperuserLocale.Text( busy ? "Waiting for host" : !valid ? "Showing last valid draft" : dirty ? "Unapplied changes" : "Current layout" );
		_state.Tooltip = _state.Text;
		_state.SetClass( "changed", dirty );
		var reason = busy ? SuperuserLocale.Text( "Waiting for the host" ) : Error;
		_apply.SetEnabled( !busy && valid && dirty, reason == "" ? SuperuserLocale.Text( "No changes to apply" ) : reason );
		_save.SetEnabled( !busy && valid, reason );
		_export.SetEnabled( valid, Error );
		_delete.SetEnabled( !busy && _selected != "" && !_session.Builtins.Contains( _selected ), SuperuserLocale.Text( "Select a saved preset." ) );
	}

	void HostChanged()
	{
		if ( !IsValid || IsDeleting ) return;
		_message = _session.Error;
		_initial = _session.Initial.Encode();
		if ( _message == "" && _pendingWire is not null && _pendingWire == _wire && Error == "" )
		{
			_origin = _wire;
			if ( _pendingName is not null ) _selected = _pendingName;
		}
		_pendingName = null;
		_pendingWire = null;
		Populate();
		Status();
	}

	void ApplyDraft()
	{
		Flush();
		if ( _session.Busy || Error != "" || _wire == _initial ) return;
		_pendingWire = _wire;
		_message = _session.Apply( _draft.Copy() );
		if ( _message != "" ) _pendingWire = null;
		Status();
	}

	void SavePreset()
	{
		Flush();
		if ( _session.Busy || Error != "" ) return;
		var updating = _selected != "" && !_session.Builtins.Contains( _selected );
		var hint = updating ? "Keep the name to update this preset or enter a new one." : "Does not apply the layout.";
		var modal = SuperuserModal.Open( this, "sm", SuperuserLocale.Text( "Save as preset" ), SuperuserLocale.Text( hint ) );
		_dialog = modal;
		var field = SuperuserSearchInput.Plain( modal.Body, SuperuserLocale.Text( "Preset name" ), "", 40 );
		if ( updating ) field.Text = _selected;
		var error = modal.Body.AddChild( new Sandbox.UI.Label( "", "modal-text" ) );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action save = () =>
		{
			if ( !IsValid || IsDeleting || _session.Busy ) return;
			var name = (field.Text ?? "").Trim();
			if ( !SBLayoutBook.ValidName( name ) ) { error.Text = SuperuserLocale.Text( "Enter a preset name of 1 to 40 characters." ); return; }
			if ( _session.Presets.ContainsKey( name ) && (!updating || name != _selected) ) { error.Text = SuperuserLocale.Text( "Choose a new preset name." ); return; }
			_pendingName = name;
			_pendingWire = _wire;
			error.Text = _session.Save( name, _draft.Copy() );
			if ( error.Text != "" ) { _pendingName = null; _pendingWire = null; return; }
			modal.Close();
			Status();
		};
		SuperuserIconButton.Confirm( modal.Footer, "Save", save );
		System.Func<string, bool> key = button => { if ( button != "enter" ) return false; save(); return true; };
		field.Keys = key;
		field.Focus();
	}

	void DeletePreset()
	{
		var name = _selected;
		System.Action remove = () =>
		{
			if ( !IsValid || IsDeleting || _session.Busy ) return;
			_message = _session.Remove( name );
			Status();
		};
		_dialog = SuperuserModal.Confirm( this, SuperuserLocale.Text( "Delete preset?" ), name, SuperuserLocale.Text( "Delete" ), remove );
	}

	void Transfer( bool export )
	{
		Flush();
		if ( export && Error != "" ) return;
		var title = SuperuserLocale.Text( export ? "Export layout" : "Import layout" );
		var hint = SuperuserLocale.Text( export ? "Press Ctrl+C to copy the selected JSON." : "Paste exported JSON. Import replaces the draft without applying it." );
		var modal = SuperuserModal.Open( this, "l", title, hint );
		_dialog = modal;
		var text = modal.Body.AddChild( new SuperuserCodeEditor( SBScoreboardLayout.MaxWire ) );
		text.SetComments( false );
		text.Code.ReadOnly = export;
		text.Load( export ? _wire : "" );
		System.Action close = modal.Close;
		modal.AddAction( SuperuserLocale.Text( export ? "Done" : "Cancel" ), "secondary", close );
		if ( export ) { text.Code.SelectRange( 0, _wire.Length ); return; }
		var error = modal.Body.AddChild( new Sandbox.UI.Label( "", "modal-text" ) );
		error.Tokenize = false;
		error.IsRich = false;
		System.Action import = () =>
		{
			if ( !IsValid || IsDeleting ) return;
			SBScoreboardLayout layout;
			try { layout = SBScoreboardLayout.Parse( text.Text.Trim() ); }
			catch ( Exception e ) { error.Text = e.Message; return; }
			modal.Close();
			Replace( layout, "" );
		};
		SuperuserIconButton.Confirm( modal.Footer, "Import", import );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !IsVisible ) return;
		var width = Box.Rect.Width * ScaleFromScreen;
		var narrow = width > 0f && width < 680f;
		if ( narrow != _narrow ) { _narrow = narrow; SetClass( "layout-narrow", narrow ); }
		ReadInputs();
		if ( _pending && RealTime.Now >= _due ) Flush();
	}

	public override void OnDeleted()
	{
		if ( _session is not null ) _session.Changed = null;
		if ( _dialog is not null && _dialog.IsValid() ) _dialog.Close();
		base.OnDeleted();
	}
}
