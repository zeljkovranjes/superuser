/// <summary>Trusted workspace for ui.readerEditor. Script previews have their own defaults and never reach the menu or a document endpoint.</summary>
public sealed class SBReaderEditor : Sandbox.UI.Panel
{
	public SBReaderEditorDraft Draft;
	public SBReaderDomain Domain, Site;
	public bool PreviewOnly;
	public string NotifyText;
	SBViewWire _page, _node;
	SuperuserMenuRoot _root;
	SBProgram _program;
	Sandbox.UI.Panel _workspace, _stage, _parking;
	SBReaderEditorInspector _inspector;
	SuperuserSegmented _tabs;
	SuperuserButton _save, _discard, _fullscreen;
	SuperuserIconButton _expand;
	Sandbox.UI.Label _hint;
	SBWorkbenchFooter _foot;
	SuperuserIconButton _undo, _redo;
	SBReaderPreview _live, _full;
	SBPageBundle _sample;
	bool _contentPending;
	Sandbox.UI.Panel _run;
	float _lastEdit;
	bool _join, _handledHistory;
	SuperuserLayer _expanded, _screen;
	SuperuserModal _dialog;
	string _error = "", _message = "", _problem = "";
	string _url, _site;
	bool _trusted, _siteTrusted, _pending, _stylePending, _busy, _notifying, _manageAfterSave;
	int _version = -1;
	float _due;
	List<string> _queue = new List<string>();
	Dictionary<string, string> _submitted = new Dictionary<string, string>();
	Dictionary<string, string> _awaiting = new Dictionary<string, string>();
	int _step, _request;
	// Leave headroom in the shared command bucket for the caller's other menu actions.
	SuperuserRateLimiter _budget = new SuperuserRateLimiter( 4, 1 );

	public void Build( SBViewWire page, SBViewWire node, bool preview, SBProgram program )
	{
		_page = page;
		_node = node;
		PreviewOnly = preview;
		_program = program;
		NotifyText = SBChatText.Clean( node.Arg( "notify", 5, "Notify readers" ), 32 );
		if ( !preview ) _root = SuperuserMenuSections.Root( this );
		AddClass( "reader-editor" );
		StyleSheet.Load( "/Code/UI/SBreen/SBReaderEditor.scss" );
		Load();
	}

	void Load()
	{
		List<SuperuserMenuSetting> fields;
		if ( PreviewOnly )
		{
			if ( _program is null ) { SuperuserEmptyState.Add( this, "Open a reader module to preview its settings." ); return; }
			fields = new List<SuperuserMenuSetting>();
			foreach ( var setting in _program.Settings )
			{
				var kind = setting.Type == "enum" ? "choice" : setting.Type == "int" ? "integer" : setting.Type == "string" ? "text" : setting.Type;
				fields.Add( new SuperuserMenuSetting { Module = _program.Id, Group = setting.Group, Key = _program.Id + "." + setting.Name,
					Kind = kind, Value = setting.Default, Document = setting.Document, Max = (float)setting.Max } );
			}
		}
		else
		{
			if ( _root is null ) return;
			_version = _root.Data.SettingsVersion;
			fields = _root.Data.Settings();
		}
		try { Draft = new SBReaderEditorDraft( _node, fields ); }
		catch ( Exception e )
		{
			if ( Draft is null ) { DeleteChildren( true ); SuperuserEmptyState.Add( this, e.Message ); }
			else Warn( e.Message );
			return;
		}
		if ( _workspace is null ) Layout();
		_message = "";
		Rebuild( true );
	}

	void Layout()
	{
		DeleteChildren( true );
		_workspace = AddChild<Sandbox.UI.Panel>( "reader-workspace" );
		var bar = _workspace.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = bar.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs rubber" );
		_tabs.Add( "pages", "Pages & Content", "", "Pages & Content" );
		_tabs.Add( "design", "Appearance & Layout", "", "Appearance & Layout" );
		_tabs.Add( "behavior", "Triggers & Behavior", "", "Triggers & Behavior" );
		_tabs.Set( "pages", false );
		System.Action<string> select = tab => { _inspector.Pull(); Rebuild( true ); };
		_tabs.Changed = select;
		System.Action expand = Expand;
		_expand = bar.AddChild( new SuperuserIconButton( "window-maximize", "Expand studio", "", expand ) );
		var split = _workspace.AddChild<Sandbox.UI.Panel>( "reader-split" );
		_inspector = split.AddChild( new SBReaderEditorInspector( this ) );
		var pane = split.AddChild<Sandbox.UI.Panel>( "ui-card studio-panel reader-simulator" );
		var head = SuperuserSectionHeader.Add( pane, "Live preview" );
		System.Action full = Fullscreen;
		_fullscreen = head.AddChild( new SuperuserButton( "Preview Fullscreen", "secondary", full ) );
		_stage = pane.AddChild<Sandbox.UI.Panel>( "studio-stage reader-stage" );
		_live = _stage.AddChild( new SBReaderPreview() );
		System.Action<int> pick = Pick;
		_live.Selected = pick;
		System.Action close = CloseSample;
		_live.Closed = close;
		_hint = SuperuserText.Clip( pane.AddChild( new Sandbox.UI.Label( "", "reader-hint" ) ) );
		_parking = pane.AddChild<Sandbox.UI.Panel>( "reader-park" );
		Domain = _parking.AddChild( new SBReaderDomain( PreviewOnly ) );
		System.Action manage = ManageDomains;
		Domain.ManageRequested = manage;
		Site = _parking.AddChild( new SBReaderDomain( PreviewOnly ) );
		Site.ManageRequested = manage;
		_foot = _workspace.AddChild( new SBWorkbenchFooter() );
		System.Action undo = () => { HistoryStep( false ); };
		System.Action redo = () => { HistoryStep( true ); };
		_undo = _foot.AddChild( new SuperuserIconButton( "undo", SuperuserLocale.Text( "Undo" ), "Ctrl+Z", undo ) );
		_redo = _foot.AddChild( new SuperuserIconButton( "redo", SuperuserLocale.Text( "Redo" ), "Ctrl+R", redo ) );
		System.Action discard = Discard;
		_discard = _foot.Button( "Reload", false, discard );
		System.Action save = () => { Save( false ); };
		_save = _foot.Button( "Save design", true, save );
	}

	public void ParkDomain()
	{
		Domain.Parent = _parking;
		Site.Parent = _parking;
	}

	void ManageDomains()
	{
		if ( _busy || !Current() ) return;
		_inspector.Pull();
		Flush();
		if ( Draft.Changes.Count == 0 && Draft.StyleProblem == "" ) { Domain.Manage(); return; }
		var modal = SuperuserModal.Open( this, "md", "Leave the editor?", "Managing trusted domains opens Core settings." );
		_dialog = modal;
		modal.Body.AddChild( new Sandbox.UI.Label( "Save your changes before leaving, or cancel to continue editing. Until the domain is trusted, readers see the local fallback.", "modal-text" ) );
		System.Action discard = () => { modal.Close(); Domain.Manage(); };
		System.Action cancel = modal.Close;
		System.Action save = () => { modal.Close(); Save( false ); _manageAfterSave = _busy; };
		modal.AddAction( "Discard & leave", "destructive", discard );
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		modal.AddAction( "Save & leave", "primary", save ).SetEnabled( _problem == "", _problem );
	}

	void Expand()
	{
		if ( _expanded is not null ) { _expanded.Close(); return; }
		_expanded = SuperuserLayer.Open( this, true );
		_expanded.StyleSheet.Load( "/Code/UI/SBreen/SBReaderEditor.scss" );
		_expanded.RememberFocus();
		_expanded.ScrimCloses = false;
		_workspace.Parent = _expanded;
		_workspace.AddClass( "studio-expanded" );
		_expand.SetIcon( "window-restore" );
		_expand.Rename( SuperuserLocale.Text( "Return to page" ) );
		System.Action restore = () =>
		{
			_expanded = null;
			if ( !IsValid || IsDeleting ) return;
			_workspace.Parent = this;
			_workspace.RemoveClass( "studio-expanded" );
			_expand.SetIcon( "window-maximize" );
			_expand.Rename( "Expand studio" );
		};
		_expanded.Closed = restore;
	}

	void CloseSample()
	{
		_live.AddClass( "reader-hidden" );
		System.Action open = Simulate;
		_stage.AddChild( new SuperuserButton( "Reopen preview", "secondary reader-reopen", open ) );
	}

	void Fullscreen()
	{
		_inspector.Pull();
		Flush();
		if ( _sample is null || Draft.StyleProblem != "" || _screen is not null ) return;
		_screen = SuperuserLayer.Open( this, true );
		_screen.StyleSheet.Load( "/Code/UI/SBreen/SBReaderEditor.scss" );
		_screen.AddClass( "reader-fullscreen" );
		_screen.ScrimCloses = false;
		_screen.RememberFocus();
		_screen.AcceptsFocus = true;
		_screen.Focus();
		_full = _screen.AddChild( new SBReaderPreview() );
		System.Action<int> choose = Pick;
		_full.Selected = choose;
		System.Action close = _screen.Close;
		_full.Closed = close;
		System.Action cleared = () => { _full = null; _screen = null; };
		_screen.Closed = cleared;
		Simulate();
	}

	public void Pick( int index )
	{
		if ( index < 0 || index >= Draft.Count || index == Draft.Selected ) return;
		_inspector.Pull();
		Draft.Selected = index;
		if ( _tabs.Value == "pages" ) Rebuild( false );
		else { Edited( false ); Flush(); }
	}

	public void Rebuild( bool top )
	{
		_inspector.Show( _tabs.Value, top );
		Edited( false );
		Flush();
	}

	public void PageAction( int index, bool duplicate )
	{
		_inspector.Pull();
		var action = SuperuserLocale.Text( duplicate ? "Duplicate" : "Delete" );
		var hint = duplicate ? "A copy will replace the next hidden page (" + Draft.PageName( Draft.Count ) + ") when you save."
			: "This removes the page from navigation and discards its unsaved edits. Add Page restores its last saved content.";
		var modal = SuperuserModal.Open( this, "sm", action + " page " + (index + 1) + "?", "" );
		_dialog = modal;
		SBRegistryRow.Plain( modal.Body, "modal-text", hint );
		System.Action cancel = modal.Close;
		System.Action apply = () =>
		{
			modal.Close();
			Draft.Selected = index;
			if ( duplicate ) Draft.Add( true );
			else Draft.Remove();
			Rebuild( false );
		};
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		modal.AddAction( action, duplicate ? "primary" : "destructive danger", apply );
	}

	public void StyleChanged( SBReaderStyle design )
	{
		Draft.Design = design;
		_stylePending = true;
		Rebuild( true );
	}

	// Continuous typing and slider drags are one undo step. Never merge separate controls or discrete actions.
	public void Continuous( Sandbox.UI.Panel control, bool style )
	{
		var now = RealTime.Now;
		var join = control == _run && now - _lastEdit < 0.75f;
		if ( !_pending ) _join = join;
		else if ( !join ) _join = false;
		_run = control;
		_lastEdit = now;
		Schedule( style );
	}

	public void Edited( bool style )
	{
		_run = null;
		_join = false;
		Schedule( style );
	}

	void Schedule( bool style )
	{
		_stylePending = _stylePending || style;
		_contentPending = _contentPending || !style;
		if ( !_pending ) _due = RealTime.Now + 0.06f;
		_pending = true;
		_error = "";
		_message = "";
	}

	void Flush()
	{
		if ( !_pending ) return;
		_pending = false;
		if ( _stylePending ) Draft.UpdateStyle();
		Draft.Remember( _stylePending, _join );
		_stylePending = false;
		_problem = Draft.Problem();
		if ( _contentPending || _sample is null )
		{
			_contentPending = false;
			try { _sample = Draft.Sample(); }
			catch ( Exception e )
			{
				_sample = null;
				_problem = e.Message;
			}
		}
		var url = Draft.Url;
		if ( url != _url ) { _url = url; Domain.Show( url ); }
		var site = Draft.Website( Draft.Selected );
		if ( site != _site )
		{
			_site = site;
			// Only its domain matters here; unlike a page in the MOTD it may have a query
			var host = SBWebPolicy.Host( site );
			Site.Show( host == "" ? site : "https://" + host );
			Site.Style.Display = site == "" ? Sandbox.UI.DisplayMode.None : Sandbox.UI.DisplayMode.Flex;
		}
		Simulate();
		Status();
	}

	void Simulate()
	{
		_trusted = Domain.Trusted;
		_siteTrusted = Site.Trusted;
		if ( _sample is null )
		{
			_hint.Text = "Shorten the pages to resume preview.";
			_hint.Tooltip = _problem;
			return;
		}
		if ( Draft.StyleProblem != "" && _live.ChildrenCount != 0 ) return;
		if ( _live.HasClass( "reader-hidden" ) )
		{
			_live.RemoveClass( "reader-hidden" );
			_stage.GetChild( 1, false ).Delete( true );
		}
		var canvas = Draft.Design.Navigation == "canvas" && Draft.Count > 1;
		_hint.Text = canvas ? "Full-Bleed shows only page 1 to players." : Draft.External( Draft.Selected ) ? _trusted ? "Live page · what players see" : "Local fallback preview · domain not whitelisted" : Draft.Design.Width + " × " + Draft.Design.Height + " px  ·  Scaled to fit";
		_hint.Tooltip = _hint.Text;
		_hint.SetClass( "reader-caution", canvas );
		Draw( _live );
		if ( _full is not null ) Draw( _full );
	}

	void Draw( SBReaderPreview view )
	{
		var index = Draft.Selected;
		view.Url = !Draft.External( index ) ? "" : _trusted && SBWebPolicy.DocumentHost( _url ) != "" ? _url : "-";
		view.Site = _siteTrusted && SBWebPolicy.Host( _site ) != "" ? _site : "";
		view.Delay = _sample.Delay;
		view.Show( Draft.Design, _sample.Title, _sample.Contents[index], _sample.Formats[index], _sample.Tabs, index );
	}

	public void Warn( string text ) { _error = text; Status(); }

	void Status()
	{
		var error = _error != "" ? _error : _problem;
		var dirty = Draft.Changes.Count > 0 || Draft.StyleProblem != "";
		_foot.ShowStatus( _busy ? SuperuserLocale.Text( "Saving" ) + " " + (_step + 1) + " / " + _queue.Count : error != "" ? "Check draft" : PreviewOnly ? "Preview only" : dirty ? "Unsaved" : "Saved",
			_busy ? "pending" : error != "" ? "error" : dirty || PreviewOnly ? "warn" : "ok",
			_busy ? "Keep this page open." : error != "" ? error : _message != "" ? _message : PreviewOnly ? "Studio cannot change the server." : dirty ? "Changes are local to this page." : "Showing server settings." );
		_undo.SetEnabled( !_busy && Draft.CanUndo, "" );
		_redo.SetEnabled( !_busy && Draft.CanRedo, "" );
		_save.SetEnabled( !PreviewOnly && !_busy && dirty && _problem == "", PreviewOnly ? "Preview only" : _problem );
		_discard.SetEnabled( !_busy, SuperuserLocale.Text( "Saving…" ) );
		_fullscreen.SetEnabled( _sample is not null && Draft.StyleProblem == "", _problem );
		_workspace.SetClass( "reader-saving", _busy );
		_inspector.Status( _busy, dirty );
	}

	void Discard()
	{
		_inspector.Pull();
		Flush();
		if ( _awaiting.Count > 0 ) { Warn( "Waiting for the latest settings. Try Reload again shortly." ); return; }
		if ( Draft.Changes.Count == 0 && Draft.StyleProblem == "" ) { Load(); return; }
		System.Action reload = Load;
		_dialog = SuperuserModal.Confirm( this, "Discard local changes?", "Reload the saved pages, layout and behavior. Unsaved edits will be lost.", "Discard", reload );
	}

	public void Transfer( bool export )
	{
		_inspector.Pull();
		Flush();
		if ( export && Draft.StyleProblem != "" ) { Warn( Draft.StyleProblem ); return; }
		var modal = SuperuserModal.Open( this, "l", SuperuserLocale.Text( export ? "Export layout" : "Import layout" ), export ? "Press Ctrl+C to copy the selected layout JSON." : "Paste layout JSON. Import changes only the draft appearance." );
		_dialog = modal;
		var editor = modal.Body.AddChild( new SuperuserCodeEditor( SBReaderStyle.Limit ) );
		editor.SetComments( false );
		editor.Code.ReadOnly = export;
		editor.Load( export ? Draft.Design.Encode() : "" );
		System.Action close = modal.Close;
		modal.AddAction( SuperuserLocale.Text( export ? "Done" : "Cancel" ), "secondary", close );
		editor.Code.FocusEditor();
		if ( export ) { editor.Code.SelectRange( 0, editor.Text.Length ); return; }
		var message = modal.Body.AddChild( new Sandbox.UI.Label( "", "modal-text" ) );
		message.IsRich = false;
		message.Tokenize = false;
		System.Action import = () =>
		{
			var json = editor.Text.Trim();
			if ( json == "" ) { message.Text = "Paste a complete exported layout first."; return; }
			SBReaderStyle design;
			try { design = SBReaderStyle.Read( json ); }
			catch ( Exception e ) { message.Text = "Check the exported layout: " + e.Message; return; }
			modal.Close();
			StyleChanged( design );
		};
		modal.AddAction( SuperuserLocale.Text( "Import layout" ), "primary", import );
	}

	bool Current() => !PreviewOnly && IsValid && !IsDeleting && _root is not null && _root.IsOpen && SBPageActions.Current( _root.Data, _page );

	public void Save( bool notify )
	{
		if ( _busy || PreviewOnly ) return;
		_inspector.Pull();
		Flush();
		if ( _problem != "" ) { Warn( _problem ); return; }
		if ( !Current() ) { Warn( "Reopen the page and check your editing permission." ); return; }
		_queue.Clear();
		_submitted.Clear();
		_notifying = notify;
		if ( notify )
		{
			if ( Draft.Changes.Count != 0 || Draft.Get( "show_on_join" ) != "true" ) { Warn( "Save the design with Show on Join enabled first." ); return; }
			var key = Draft.RevisionKey;
			_queue.Add( key );
			_submitted[key] = (Draft.Number( key ) + 1).ToString();
		}
		else
		{
			// Prepare hidden documents before publishing the new order and visible count.
			foreach ( var key in Draft.Changes.Keys )
			{
				_submitted[key] = Draft.Changes[key];
				if ( key != "reader_order" && key != "tabs" && key != "mode" ) _queue.Add( key );
			}
			foreach ( var key in new string[] { "reader_order", "tabs", "mode" } ) if ( _submitted.ContainsKey( key ) ) _queue.Add( key );
		}
		if ( _queue.Count == 0 ) return;
		foreach ( var key in _queue ) if ( !Writable( key ) ) { Warn( "Server settings changed or access was revoked. Reload before saving." ); return; }
		SuperuserMenuSections.ReleaseKeys( _inspector );
		_run = null;
		_busy = true;
		_step = 0;
		_request = 0;
		_error = "";
		Status();
		SendNext();
	}

	SuperuserMenuSetting Snapshot( string key )
	{
		var expected = Draft.Fields[key];
		foreach ( var item in _root.Data.Settings() ) if ( item.Key == expected.Key ) return item;
		return null;
	}

	bool Writable( string key )
	{
		var expected = Draft.Fields[key];
		var item = Snapshot( key );
		return item is not null && item.Module == _node.Module && item.Document == expected.Document && item.Kind == expected.Kind
			&& item.Value == expected.Value;
	}

	void SendNext()
	{
		var key = _queue[_step];
		if ( _request == 0 )
		{
			if ( !_budget.Allow( "editor", RealTime.Now, 1 ) ) return;
			if ( !Current() || !Writable( key ) ) { Failed( "Server settings changed. Reload before saving." ); return; }
			var item = Draft.Fields[key];
			var value = _submitted[key];
			_request = item.Document ? SBDocumentEdit.Send( this, item.Key, value ) : SuperuserMenuSections.Run( this, "set " + item.Key + " " + SuperuserMenuLines.Quote( value ) );
			if ( _request == 0 ) Failed( "Could not send " + item.Key + ". Check the connection and save again." );
			return;
		}
		var result = _root.Data.Result( _request );
		if ( result is not null && result.State == "pending" ) return;
		if ( result is null || result.State != "ok" ) { Failed( result is null || result.Text == "" ? "No response for " + key + ". Check the server and save again." : result.Text ); return; }
		if ( Snapshot( key )?.Value == Draft.Fields[key].Value ) _awaiting[key] = Draft.Fields[key].Value;
		Draft.Saved( key, _submitted[key] );
		_request = 0;
		_step++;
		if ( _step == _queue.Count )
		{
			_busy = false;
			_message = _notifying ? "Players will see the update on their next join." : "Changes saved to the server.";
		}
		Status();
		if ( !_busy && _manageAfterSave )
		{
			_manageAfterSave = false;
			if ( Current() && Draft.Changes.Count == 0 ) Domain.Manage();
		}
	}

	void Failed( string reason )
	{
		_busy = false;
		_manageAfterSave = false;
		_request = 0;
		Warn( (_step == 0 ? "" : _step + " saved. ") + reason );
	}

	public void HistoryStep( bool redo )
	{
		_handledHistory = true;
		if ( _busy || _screen is not null ) return;
		foreach ( var child in SuperuserLayer.Host( _workspace ).Children )
			if ( child is SuperuserLayer layer && layer != _expanded && !layer.IsClosing ) return;
		_inspector.Pull();
		Flush();
		var selected = Draft.Slot( Draft.Selected );
		if ( !Draft.Step( redo ) ) return;
		_inspector.RememberFocus( selected == Draft.Slot( Draft.Selected ) );
		Rebuild( false );
		_inspector.RestoreFocus();
	}

	void HistoryShortcuts()
	{
		// Text entries handle their own ButtonEvent, including in the expanded workspace.
		if ( _handledHistory ) { _handledHistory = false; return; }
		if ( PreviewOnly || _busy || !_root.IsOpen || _screen is not null ) return;
		if ( !Input.Keyboard.Down( "ctrl" ) && !Input.Keyboard.Down( "lctrl" ) && !Input.Keyboard.Down( "rctrl" ) ) return;
		var z = Input.Keyboard.Pressed( "z" );
		if ( !z && !Input.Keyboard.Pressed( "r" ) && !Input.Keyboard.Pressed( "y" ) ) return;
		if ( Input.Keyboard.Down( "alt" ) || Input.Keyboard.Down( "lalt" ) || Input.Keyboard.Down( "ralt" ) ) return;
		foreach ( var panel in _root.Descendants )
			if ( panel is Sandbox.UI.TextEntry && panel.HasFocus ) return;
		var shift = Input.Keyboard.Down( "shift" ) || Input.Keyboard.Down( "lshift" ) || Input.Keyboard.Down( "rshift" );
		if ( z || !shift ) HistoryStep( !z || shift );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !PreviewOnly && _root is null ) _root = SuperuserMenuSections.Root( this );
		if ( !PreviewOnly && _root is not null && _version != _root.Data.SettingsVersion )
		{
			_version = _root.Data.SettingsVersion;
			if ( Draft is null ) { Load(); return; }
			if ( !_busy ) { Domain.PolicyChanged(); Site.PolicyChanged(); }
			if ( _awaiting.Count > 0 )
				foreach ( var key in Draft.Fields.Keys )
					if ( _awaiting.ContainsKey( key ) && Snapshot( key )?.Value != _awaiting[key] ) _awaiting.Remove( key );
		}
		if ( Draft is null ) return;
		if ( _busy ) SendNext();
		if ( !IsValid || IsDeleting || !IsVisible ) return;
		var width = _workspace.Box.Rect.Width * _workspace.ScaleFromScreen;
		var stacked = width > 0 && width < 720;
		_workspace.SetClass( "reader-stack", stacked );
		if ( !_busy ) _inspector.Pull();
		HistoryShortcuts();
		if ( _pending && RealTime.Now >= _due ) Flush();
		else if ( _trusted != Domain.Trusted || _siteTrusted != Site.Trusted ) Simulate();
	}

	public override void OnDeleted()
	{
		if ( _dialog is not null && _dialog.IsValid() ) _dialog.Close();
		if ( _screen is not null && _screen.IsValid() ) _screen.Close();
		if ( _expanded is not null && _expanded.IsValid() ) _expanded.Close();
		base.OnDeleted();
	}
}
