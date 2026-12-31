/// <summary>Owner workspace. A draft needs one explicit save before it can reload on idle.
/// A failed check leaves the working copy and last good native preview in place.</summary>
public sealed class SBStudio : Sandbox.UI.Panel
{
	SBStudioProject _project;
	SuperuserDropdown _projects;
	SuperuserButton _save;
	SuperuserButton _publish;
	SuperuserButton _signIn;
	int _accountRevision;
	SuperuserButton _editLocal;
	SuperuserButton _remove;
	SuperuserButton _previewButton;
	SuperuserButton _docsButton;
	SBDocs _docs;
	bool _showDocs;
	int _observed;
	float _saveAt;
	SuperuserChip _state;
	SBStudioFiles _files;
	SuperuserCodeEditor _editor;
	SBStudioCompletion _completion;
	SBStudioPickerAnchor _picker;
	SBStudioOutput _output;
	Sandbox.UI.Panel _previewPane;
	Sandbox.UI.Panel _sample;
	SuperuserChip _previewState;
	Sandbox.UI.Panel _workspace;
	SBPagePreview _preview;
	System.Func<string, bool> _editorKey;
	Dictionary<string, string> _versions = new Dictionary<string, string>();
	bool _open;
	bool _busy;
	bool _showPreview;
	bool _indexed;
	int _generation;
	SBHub _service;
	bool _compact;
	bool _previewDirty;
	string _next;
	int _epoch;
	int _reveal = -1;

	public SBStudio()
	{
		AddClass( "sb-studio" );
		StyleSheet.Load( "/Code/UI/SBreen/SBStudio.scss" );
		var bar = AddChild<Sandbox.UI.Panel>( "studio-toolbar" );
		_projects = bar.AddChild( new SuperuserDropdown() );
		_projects.AddClass( "studio-projects" );
		_projects.Mono = true;
		System.Action<string> pick = value =>
		{
			_projects.Set( _project.Id, false );
			if ( value == ":new" ) Start( "hello" );
			else if ( value != "" ) LoadProject( value );
		};
		_projects.Changed = pick;
		System.Action reload = () => Index( "" );
		bar.AddChild( new SuperuserIconButton( "reset", SuperuserLocale.Text( "Refresh project list" ), "", reload ) );
		_state = SuperuserStatusBadge.Add( bar, "", "" );
		_state.AddClass( "studio-status" );
		bar.AddChild<Sandbox.UI.Panel>( "studio-spacer" );
		System.Action docs = () => Docs( !_showDocs );
		_docsButton = SuperuserFilterChip.Add( bar, "Docs", "", docs );
		System.Action preview = () => Preview( !_showPreview );
		_previewButton = SuperuserFilterChip.Add( bar, SuperuserLocale.Text( "Preview" ), "", preview );
		System.Action save = SaveProject;
		_save = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Save" ), "primary", save ) );
		System.Action publish = Publish;
		_publish = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Publish to Registry" ), "ghost", publish ) );
		_signIn = SBSteamAccount.Button( bar );
		System.Action edit = EditLocal;
		_editLocal = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Edit locally" ), "ghost", edit ) );

		_workspace = AddChild<Sandbox.UI.Panel>( "studio-workspace" );
		var middle = _workspace.AddChild<Sandbox.UI.Panel>( "studio-center" );
		var nav = middle.AddChild<Sandbox.UI.Panel>( "ui-nav studio-nav" );
		var tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs studio-tabs" );
		System.Action<string> select = SelectFile;
		System.Action<string> start = Start;
		System.Action sync = Remember;
		_files = _workspace.AddChild( new SBStudioFiles( tabs, select, start, sync ) );
		_workspace.SetChildIndex( _files, 0 );
		System.Action remove = RemoveProject;
		_remove = _files.AddChild( new SuperuserButton( SuperuserLocale.Text( "Remove module" ), "destructive", remove ) );
		_editor = middle.AddChild( new SuperuserCodeEditor( SBCompiler.MaximumBytes ) );
		_editorKey = _editor.Code.Keys;
		System.Func<string, bool> keys = Key;
		_editor.Code.Keys = keys;
		System.Func<string, int, int, int[]> highlight = (text, from, length) => SBStudioSource.HighlightWindow( text, from, length );
		_editor.HighlightWindow = highlight;
		System.Func<string, SuperuserCodeProblem> check = CheckFile;
		_editor.Check = check;
		System.Action<SBDiagnostic> jump = Jump;
		System.Action console = ConsoleSnapshot;
		_output = middle.AddChild( new SBStudioOutput( jump, console ) );
		_previewPane = _workspace.AddChild<Sandbox.UI.Panel>( "studio-preview hidden" );
		var head = SuperuserSectionHeader.Add( _previewPane, SuperuserLocale.Text( "Draft" ) );
		_previewState = SuperuserStatusBadge.Add( head, "", "" );
		head.AddChild( new SuperuserIconButton( "close", SuperuserLocale.Text( "Close preview" ), "", preview ) );
		_sample = _previewPane.AddChild<Sandbox.UI.Panel>( "studio-sample superuser-scroll" );
		_completion = AddChild( new SBStudioCompletion( _editor.Code ) );
		_picker = new SBStudioPickerAnchor( this, _editor.Code, _completion );
	}

	public bool Editable => _open && _project is not null && !_project.Registry && SBClient.Allowed( this );

	public void Insert( string snippet )
	{
		if ( !Editable || string.IsNullOrEmpty( snippet ) ) return;
		_completion.Dismiss();
		var entry = _editor.Code;
		if ( !entry.ReplaceRange( entry.SelectionFrom, entry.SelectionTo, snippet ) )
		{
			Failure( SuperuserLocale.Text( "The snippet exceeds the file size limit." ), null );
			return;
		}
		entry.FocusEditor();
		Sync();
	}

	public void Open( string id )
	{
		if ( !SBClient.Allowed( this ) ) { Lock(); return; }
		if ( _open && string.IsNullOrEmpty( id ) ) return;
		RemoveClass( "hidden" );
		_open = true;
		_picker.Inventory ??= new SBStudioInventoryClient( SuperuserMenuSections.Data( this ) );
		_completion.Inventory = _picker.Inventory;
		if ( _project is null )
		{
			Use( SBStudioProject.Draft( "hello" ) );
			if ( id == ":new" ) id = "";
		}
		PublishButtons();
		if ( _busy ) { _next = id; return; }
		if ( !_indexed ) Index( id );
		else Navigate( id );
	}

	public void Close()
	{
		_open = false;
		_indexed = false;
		_next = null;
		_completion.Dismiss();
		_picker.Reset();
		_picker.Inventory?.Clear();
		SuperuserMenuSections.ReleaseKeys( this );
		_projects.Close();
	}

	void Lock()
	{
		Close();
		_epoch++;
		Busy( false );
		_versions.Clear();
		_projects.ClearChoices();
		AddClass( "hidden" );
	}

	public bool Back()
	{
		if ( _completion.Dismiss() ) return true;
		if ( _showDocs ) { Docs( false ); _editor.Code.FocusEditor(); return true; }
		if ( !_showPreview ) return false;
		Preview( false );
		return true;
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_open ) return;
		if ( !SBClient.Allowed( this ) ) { Lock(); return; }
		var connected = _service is not null && _service.IsValid();
		if ( _indexed && (!connected || _accountRevision != _service.Client.Steam.Revision) )
		{
			_indexed = connected && _service.Client.Steam.Indexed;
			PublishButtons();
		}
		var offline = connected && _service.Client.RegistryPaused;
		if ( _registryOffline != offline ) { _registryOffline = offline; Busy( _busy ); }
		var compact = Box.Rect.Width * ScaleFromScreen < 920f;
		if ( _compact != compact ) { _compact = compact; SetClass( "studio-compact", compact ); }
		Sync();
		AutoSave( RealTime.Now );
		if ( _indexed && !_busy && !SBClient.Busy() && connected && _service.CatalogVersion != _generation )
		{
			_generation = _service.CatalogVersion;
			Index( null );
		}
		if ( !_project.Registry )
		{
			if ( !_picker.Showing ) _completion.UpdateFor( _project );
			_picker.UpdateFor( _project );
		}
		if ( _reveal >= 0 )
		{
			var rect = _editor.Code.RectAt( _reveal );
			if ( rect.Height > 0f )
			{
				_editor.Code.ScrollIntoView( rect.Grow( 0f, 8f * ScaleToScreen ) );
				_reveal = -1;
			}
		}
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		if ( e.HasCtrl && !e.HasShift && !e.HasAlt && (e.Button == "s" || e.Button == "r") && Editable )
		{
			e.StopPropagation = true;
			SaveProject();
			return;
		}
		base.OnButtonTyped( e );
	}

	bool Key( string key )
	{
		if ( !_open || !SBClient.Allowed( this ) ) return true;
		if ( key == "ctrl+shift+space" && !_project.Registry ) return _picker.Open( _project );
		if ( !_project.Registry && _completion.Key( key, _project ) ) return true;
		// Use the project transaction rather than the editor's optimistic single-document Save.
		if ( key == "ctrl+s" || key == "ctrl+r" ) { SaveProject(); return true; }
		if ( _project.Registry && (key == "ctrl+h"
			|| key == "ctrl+/" || key == "ctrl+slash" || key == "ctrl+divide") ) return true;
		return _editorKey( key );
	}

	void Use( SBStudioProject project )
	{
		_project = project;
		_observed = project.Revision;
		_saveAt = 0f;
		if ( _docs is not null ) _docs.RefreshPage();
		_completion.Dismiss();
		_preview = null;
		_sample.DeleteChildren( true );
		_output.ClearConsole( "" );
		_editor.Code.ReadOnly = project.Registry;
		SetClass( "studio-readonly", project.Registry );
		_files.Rebuild( project );
		LoadFile();
		Projects();
		if ( _output.ShowingConsole ) ConsoleSnapshot();
	}

	void Remember()
	{
		Sync();
		_project.Carets[_project.Active] = _editor.Code.CaretAt;
	}

	void Sync()
	{
		if ( _project.Registry || _project.Files[_project.Active] == _editor.Text ) return;
		_project.Edit( _editor.Text );
		_files.Size( false );
	}

	void SelectFile( string name )
	{
		if ( name == _project.Active ) { _editor.Code.FocusEditor(); return; }
		if ( _project.Active != "" ) Remember();
		_project.Active = name;
		LoadFile();
	}

	void LoadFile()
	{
		_picker.Reset();
		_reveal = -1;
		var name = _project.Active;
		_files.SelectFile();
		_editor.Load( _project.Files[name] );
		if ( _project.Carets.ContainsKey( name ) ) _editor.Code.PutCaret( _project.Carets[name] );
		_completion.CancelSnippet();
		_completion.Reset();
		_editor.Print( _project.Registry ? "" : "Ctrl+Space · Ctrl+Shift+Space" );
	}

	SuperuserCodeProblem CheckFile( string source )
	{
		if ( _project is null ) return null;
		Sync();
		Check();
		foreach ( var issue in _project.Result.Diagnostics )
		{
			if ( issue.File != _project.Active || issue.Severity != "error" || issue.Line < 1 ) continue;
			var problem = new SuperuserCodeProblem();
			problem.Line = issue.Line;
			problem.Column = issue.Column;
			problem.Message = issue.Message;
			return problem;
		}
		return null;
	}

	List<string> _pins;

	void Check()
	{
		if ( _project.Result is not null ) return;
		_project.Check();
		var program = _project.Result.Program;
		if ( program is not null && _pins is not null ) foreach ( var pin in program.Addons.Keys )
			if ( !program.Addons[pin] && !_pins.Contains( pin ) && _project.Result.Diagnostics.Count < SBCompiler.MaximumDiagnostics )
				_project.Result.Diagnostics.Add( new SBDiagnostic { Line = 1, Column = 1, Severity = "warning", Message = pin + " is not installed here. This check returns false." } );
		_output.Diagnostics( _project.Result.Diagnostics );
		var valid = _project.Result.Program is not null;
		_previewState.Set( valid || _project.LastGood is null ? "" : SuperuserLocale.Text( "Last valid draft" ), valid ? "" : "warn" );
		_previewState.SetClass( "hidden", valid || _project.LastGood is null );
		_previewDirty = _previewDirty || valid || _preview is null;
		if ( _showPreview ) RenderPreview();
		if ( !valid )
		{
			_state.Set( SuperuserLocale.Text( "Check failed" ), "error" );
			return;
		}
		if ( _busy ) return;
		Status();
	}

	void Status()
	{
		if ( _project.Registry ) _state.Set( SuperuserLocale.Text( "Read only" ), "" );
		else if ( _project.Dirty() ) _state.Set( SuperuserLocale.Text( "Unsaved" ), "warn" );
		else if ( _project.Id == "" ) _state.Set( SuperuserLocale.Text( "Draft" ), "" );
		else _state.Set( SuperuserLocale.Text( "Ready" ), "ok" );
	}

	void Jump( SBDiagnostic issue )
	{
		if ( !_project.Files.ContainsKey( issue.File ) ) return;
		if ( _compact ) Preview( false );
		SelectFile( issue.File );
		var text = _editor.Text;
		var lines = _editor.Code.Lines;
		var line = issue.Line > lines.Count ? text.Length : lines.Start( Math.Max( 0, issue.Line - 1 ) );
		var at = line + Math.Clamp( issue.Column - 1, 0, SuperuserCodeText.LineEnd( text, line ) - line );
		_editor.JumpTo( at, Math.Max( at + 1, SuperuserCodeText.WordEnd( text, at ) ) );
		_reveal = at;
	}

	void Docs( bool show )
	{
		_completion.Dismiss();
		if ( show && _showPreview ) Preview( false );
		if ( show && _docs is null ) _docs = _workspace.AddChild( new SBDocs( this ) );
		_showDocs = show;
		SuperuserFilterChip.SetActive( _docsButton, show );
		if ( _docs is not null ) _docs.SetClass( "hidden", !show );
		_workspace.SetClass( "previewing", show );
	}

	void Preview( bool show )
	{
		if ( show && _showDocs ) Docs( false );
		_completion.Dismiss();
		_showPreview = show;
		SuperuserFilterChip.SetActive( _previewButton, show );
		_previewPane.SetClass( "hidden", !show );
		_workspace.SetClass( "previewing", show );
		if ( show ) { Sync(); Check(); RenderPreview(); }
	}

	void RenderPreview()
	{
		if ( !_previewDirty ) return;
		_previewDirty = false;
		if ( _preview is null ) _preview = _sample.AddChild( new SBPagePreview() );
		_preview.Show( _project.LastGood );
	}

	void Projects()
	{
		_projects.ClearChoices();
		if ( _project.Id == "" ) _projects.Add( "", SuperuserLocale.Text( "New module" ) );
		_projects.Add( ":new", SuperuserLocale.Text( "+ New Module" ) );
		foreach ( var id in _versions.Keys ) _projects.AddWithHint( id, id, _versions[id] );
		if ( _project.Id != "" && !_versions.ContainsKey( _project.Id ) ) _projects.Add( _project.Id, _project.Id );
		_projects.Set( _project.Id, false );
		_remove.SetClass( "hidden", _project.Id == "" );
		_save.SetClass( "hidden", _project.Registry );
		PublishButtons();
		_editLocal.SetClass( "hidden", !_project.Registry );
	}

	void PublishButtons()
	{
		var steam = _service is not null && _service.IsValid() ? _service.Client.Steam : null;
		_accountRevision = steam is null ? 0 : steam.Revision;
		var hide = !_indexed || steam is null || !steam.Indexed || _project.Registry || _project.Localizing;
		var signIn = steam is not null && steam.PublicHost && !steam.SignedIn;
		_publish.SetClass( "hidden", hide || signIn );
		_signIn.SetClass( "hidden", hide || !signIn );
	}

	void Index( string requested )
	{
		var query = new JsonObject();
		query["index"] = JsonValue.Create( true );
		System.Action<JsonObject> done = reply =>
		{
			_indexed = _open;
			_service = SBHub.Find();
			_generation = _service is null ? 0 : _service.CatalogVersion;
			_picker.Inventory.Clear();
			_pins = reply["pins"] is JsonArray ? SuperuserJson.Texts( reply, "pins", 512, 160, "projects" ) : null;
			if ( _service is not null ) _service.Client.Steam.Use( reply );
			_versions.Clear();
			var projects = reply["projects"] as JsonArray;
			for ( int i = 0; i < projects.Count && i < SuperuserUiLimits.MostChoices; i++ )
			{
				var row = projects[i] as JsonObject;
				var id = SuperuserMenuHostRows.Text( row, "id" );
				var version = SuperuserMenuHostRows.Text( row, "version" );
				_versions[id] = SuperuserMenuHostRows.Bool( row, "registry" ) ? "Registry · " + version : version;
			}
			Projects();
			if ( requested is not null && _open && _next is null ) Navigate( requested );
		};
		Send( "projects", query, done );
	}

	void Navigate( string id )
	{
		if ( id == ":new" ) Start( "hello" );
		else if ( id != "" && id != _project.Id ) LoadProject( id );
	}

	void Replace( System.Action change )
	{
		if ( _busy || !_open || !SBClient.Allowed( this ) ) return;
		Sync();
		if ( !_project.Dirty() ) { change(); return; }
		SuperuserModal.Confirm( this, SuperuserLocale.Text( "Discard unsaved changes?" ), SuperuserLocale.Text( "Opening another project replaces your working copy." ), SuperuserLocale.Text( "Discard" ), change );
	}

	void Start( string template )
	{
		System.Action start = () => Use( SBStudioProject.Draft( template ) );
		Replace( start );
	}

	void LoadProject( string id )
	{
		System.Action fetch = () =>
		{
			var request = new JsonObject();
			request["id"] = JsonValue.Create( id );
			var revision = _project.Revision;
			System.Action<JsonObject> done = reply =>
			{
				if ( !_open || _next is not null ) return;
				Sync();
				if ( revision != _project.Revision ) { Status(); return; }
				if ( reply["projects"] is not JsonArray rows || rows.Count != 1 || rows[0] is not JsonObject item || SuperuserMenuHostRows.Text( item, "id" ) != id )
				{
					Failure( SuperuserLocale.Text( "Project not found. Refresh the project list." ), null );
					return;
				}
				SBStudioProject loaded;
				try { loaded = SBStudioProject.Read( item ); }
				catch ( Exception e ) { Failure( e.Message, null ); return; }
				_versions[id] = (loaded.Registry ? "Registry · " : "") + SuperuserMenuHostRows.Text( item, "version" );
				Use( loaded );
				var error = SuperuserMenuHostRows.Text( item, "error" );
				if ( error != "" ) Failure( error, null );
			};
			Send( "projects", request, done );
		};
		Replace( fetch );
	}

	bool CanWrite()
	{
		if ( _busy || !Editable ) return false;
		Sync();
		if ( _project.Result is null ) Check();
		else _output.Diagnostics( _project.Result.Diagnostics );
		if ( _project.Result.Program is null ) { _output.Reveal(); return false; }
		return true;
	}

	void AutoSave( float now )
	{
		if ( _project.Registry ) return;
		if ( _observed != _project.Revision )
		{
			_observed = _project.Revision;
			_saveAt = now + 1f;
		}
		if ( _saveAt <= 0f || now < _saveAt || _busy || SBClient.Busy() ) return;
		_saveAt = 0f;
		// Never install a new ID, publish a draft or act behind a confirmation dialog.
		if ( _project.Id == "" || !_project.Dirty() ) return;
		if ( SuperuserLayer.AnyOpen( SuperuserLayer.Host( this ) ) ) { _saveAt = now + 1f; return; }
		Check();
		if ( _project.Result.Program is null || _project.Result.Program.Id != _project.Id ) return;
		SaveProject();
	}

	void SaveProject()
	{
		if ( !CanWrite() ) return;
		_observed = _project.Revision;
		_saveAt = 0f;
		var program = _project.Result.Program;
		var files = new Dictionary<string, string>();
		foreach ( var name in _project.Files.Keys ) files[name] = _project.Files[name];
		System.Action<JsonObject> saved = reply =>
		{
			Sync();
			_project.Saved( reply, files );
			_versions[_project.Id] = program.Version;
			Projects();
			if ( _project.Dirty() ) Status();
			else
			{
				_editor.MarkSaved();
				_state.Set( SuperuserLocale.Text( "Saved & reloaded" ), "ok" );
			}
			if ( _open && _output.ShowingConsole && _next is null ) ConsoleSnapshot();
		};
		Send( "save", _project.Payload( "" ), saved );
	}

	void EditLocal()
	{
		if ( _busy || !_project.Registry || !SBClient.Allowed( this ) ) return;
		if ( _project.Follow ) { Failure( "Unsubscribe in Registry before editing this copy. Your installed files will stay here.", null ); return; }
		var project = _project;
		System.Action edit = () =>
		{
			if ( !_open || _busy || _project != project || !SBClient.Allowed( this ) ) return;
			Remember();
			project.Registry = false;
			project.Localizing = true;
			Use( project );
			_editor.Code.FocusEditor();
		};
		SuperuserModal.Confirm( this, "Edit locally?", "The first valid change replaces the installed copy on this server. Local edits use separate saved fields. The registry release stays unchanged.", "Edit locally", edit );
	}

	void Publish()
	{
		if ( !CanWrite() || _service is null || !_service.IsValid() ) return;
		var account = _service.Client.Steam;
		var accountRevision = account.Revision;
		var program = _project.Result.Program;
		var modal = SuperuserModal.Open( this, "sm", SuperuserLocale.Text( "Publish to Registry" ), program.Id );
		modal.Body.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "The Registry owner reviews the first release of each new module ID. Updates publish automatically after compiler and permission checks. Released files are public. Unchanged files keep their release number." ), "modal-text" ) );
		SuperuserSectionHeader.Add( modal.Body, SuperuserLocale.Text( "Description" ) );
		SBRegistryRow.Plain( modal.Body, "modal-text", program.Description == "" ? "Add description: \"...\" to the module header." : program.Description );
		SuperuserSectionHeader.Add( modal.Body, SuperuserLocale.Text( "Changelog" ) );
		SBRegistryRow.Plain( modal.Body, "modal-text", program.Changelog == "" ? "Add changelog: \"...\" to the module header." : program.Changelog );
		var category = modal.Body.AddChild( new SuperuserDropdown() );
		category.Add( "utility", SuperuserLocale.Text( "Utility" ) );
		category.Add( "ui", "UI" );
		category.Add( "moderation", SuperuserLocale.Text( "Moderation" ) );
		category.Add( "gameplay", SuperuserLocale.Text( "Gameplay" ) );
		category.Set( "utility", false );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "ghost", cancel );
		var revision = _project.Revision;
		System.Action publish = () =>
		{
			modal.Close();
			if ( !CanWrite() || _project.Revision != revision || _service is null || !_service.IsValid()
				|| _service.Client.Steam != account || account.Revision != accountRevision ) return;
			System.Action<JsonObject> published = reply =>
			{
				if ( SuperuserMenuHostRows.Bool( reply, "pending" ) )
				{
					_state.Set( SuperuserLocale.Text( "Pending review" ), "warn" );
					SuperuserToasts.Show( this, SuperuserLocale.Text( "Submitted for owner review. This module is not public yet." ), "info", "", null );
					return;
				}
				_state.Set( SuperuserLocale.Text( "Published" ) + " v" + SuperuserMenuHostRows.Text( reply, "version" ), "ok" );
			};
			Send( "registry.publish", _project.Payload( category.Value ), published );
		};
		modal.AddAction( SuperuserLocale.Text( "Publish" ), "secondary", publish );
	}

	void RemoveProject()
	{
		if ( _busy || _project.Id == "" || !SBClient.Allowed( this ) ) return;
		System.Action remove = () =>
		{
			Sync();
			var revision = _project.Revision;
			System.Action<JsonObject> removed = reply =>
			{
				Sync();
				_versions.Remove( _project.Id );
				if ( _project.Revision != revision )
				{
					_project.Id = "";
					_project.Hash = "";
					_project.Registry = false;
					Projects();
				}
				else if ( _open ) Use( SBStudioProject.Draft( "hello" ) );
				else _project = null;
				_state.Set( SuperuserLocale.Text( "Removed" ), "ok" );
			};
			Send( "remove", _project.Identity(), removed );
		};
		SuperuserModal.Confirm( this, SuperuserLocale.Text( "Remove module?" ), _project.Id + ": " + SuperuserLocale.Text( "Unload this project and discard its working copy?" ), SuperuserLocale.Text( "Remove" ), remove );
	}

	void ConsoleSnapshot()
	{
		if ( _busy || !_open ) return;
		if ( _project.Id == "" ) { _output.ClearConsole( SuperuserLocale.Text( "Save this module to see print() output." ) ); return; }
		var request = new JsonObject();
		request["id"] = JsonValue.Create( _project.Id );
		System.Action<JsonObject> done = reply => _output.ConsoleLines( reply["lines"] as JsonArray );
		Send( "console", request, done );
	}

	void Failure( string message, JsonArray details )
	{
		_state.Set( SuperuserLocale.Text( "Failed" ), "error" );
		_output.Failure( message, details );
	}

	bool _registryOffline;

	void Busy( bool busy )
	{
		_busy = busy;
		_projects.SetClass( "disabled", busy );
		var reason = SuperuserLocale.Text( "Waiting for the host" );
		_save.SetEnabled( !busy, reason );
		_publish.SetEnabled( !busy && !_registryOffline, _registryOffline ? "Registry offline" : reason );
		_remove.SetEnabled( !busy, reason );
	}

	void Send( string operation, JsonObject request, System.Action<JsonObject> done )
	{
		if ( _busy || !_open || !SBClient.Allowed( this ) ) return;
		Busy( true );
		var epoch = _epoch;
		var write = operation == "save" || operation == "registry.publish" || operation == "remove";
		if ( write ) _state.Set( SuperuserLocale.Text( operation == "save" ? "Saving" : operation == "remove" ? "Removing" : "Publishing" ), "pending" );
		System.Action<string> result = json =>
		{
			if ( Parent is null || IsDeleting || epoch != _epoch ) return;
			Busy( false );
			if ( !SBClient.Allowed( this ) ) { Lock(); return; }
			var reply = SuperuserJson.Parse( json );
			if ( operation == "registry.publish" ) SBClient.Unavailable( reply );
			if ( operation == "save" && reply["approval"] is not null )
			{
				var draft = _project;
				var revision = draft.Revision;
				_state.Set( SuperuserLocale.Text( "Review changes" ), "warn" );
				System.Action approve = () =>
				{
					Sync();
					if ( draft != _project || revision != draft.Revision ) { Failure( "The draft changed. Save again.", null ); return; }
					request["approval"] = JsonValue.Create( SuperuserMenuHostRows.Text( reply, "approval" ) );
					Send( operation, request, done );
				};
				SuperuserModal.Confirm( this, "Apply these changes?", SuperuserMenuHostRows.Text( reply, "review" ), "Apply", approve );
				return;
			}
			if ( SuperuserMenuHostRows.Bool( reply, "ok" ) ) done( reply );
			else Failure( SuperuserMenuHostRows.Text( reply, "error" ), reply["diagnostics"] as JsonArray );
			if ( _open && _next is not null && !_busy )
			{
				var id = _next;
				_next = null;
				Navigate( id );
			}
		};
		SBClient.Send( operation, request.ToJsonString(), result );
	}
}
