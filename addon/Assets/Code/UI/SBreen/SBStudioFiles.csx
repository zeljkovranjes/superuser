/// <summary>Explorer and tab strip share one project. main.sbreen is the fixed manifest and always comes first.</summary>
public sealed class SBStudioFiles : Sandbox.UI.Panel
{
	SBStudioProject _project;
	Sandbox.UI.Panel _tree;
	Sandbox.UI.Panel _nav;
	SuperuserSegmented _tabs;
	Sandbox.UI.Panel _reveal;
	SuperuserButton _new;
	SuperuserDropdown _templates;
	Dictionary<string, SuperuserButton> _rows = new Dictionary<string, SuperuserButton>();
	Dictionary<string, Sandbox.UI.Panel> _cells = new Dictionary<string, Sandbox.UI.Panel>();
	System.Action<string> _switch;
	System.Action _sync;
	Sandbox.UI.Label _size;
	int _otherBytes;
	int _generation;

	public SBStudioFiles( Sandbox.UI.Panel nav, System.Action<string> select, System.Action<string> starter, System.Action sync )
	{
		_nav = nav;
		_switch = select;
		_sync = sync;
		AddClass( "studio-files" );
		_templates = AddChild( new SuperuserDropdown() );
		SBStudioTemplates.Add( _templates );
		System.Action<string> pick = id =>
		{
			if ( id == "" ) return;
			_templates.Set( "", false );
			starter( id );
		};
		_templates.Changed = pick;
		SuperuserSectionHeader.Add( this, SuperuserLocale.Text( "Files" ) );
		_tree = AddChild<Sandbox.UI.Panel>( "studio-tree superuser-scroll" );
		_tree.CanDragScroll = false;
		System.Action create = () => FileDialog( "" );
		_new = AddChild( new SuperuserButton( SuperuserLocale.Text( "+ New File" ), "ghost studio-new", create ) );
		_size = AddChild( new Sandbox.UI.Label( "", "studio-size" ) );
	}

	public void Rebuild( SBStudioProject project )
	{
		_generation++;
		_project = project;
		_rows.Clear();
		_cells.Clear();
		_tree.DeleteChildren( true );
		_nav.DeleteChildren( true );
		_tabs = _nav.AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_tabs.Changed = _switch;
		AddFile( SBStudioProject.Main );
		var rest = new List<string>();
		foreach ( var name in project.Files.Keys )
		{
			if ( name == SBStudioProject.Main ) continue;
			var at = 0;
			while ( at < rest.Count && string.CompareOrdinal( rest[at], name ) < 0 ) at++;
			rest.Insert( at, name );
		}
		foreach ( var name in rest ) AddFile( name );
		_new.SetClass( "hidden", project.Registry );
		_new.SetEnabled( project.Files.Count < SBCompiler.MaximumFiles, SuperuserLocale.Text( "Up to 16 files per project" ) );
	}

	void AddFile( string name )
	{
		var row = _tree.AddChild<Sandbox.UI.Panel>( "studio-file" );
		System.Action choose = () => _switch( name );
		var button = row.AddChild( new SuperuserButton( name, "ghost studio-path", choose ) );
		SuperuserText.Clip( button.GetChild( 0, false ) as Sandbox.UI.Label );
		_rows[name] = button;
		_cells[name] = _tabs.Add( name, name, "", "" );
		if ( _project.Registry || name == SBStudioProject.Main ) return;
		System.Action rename = () => FileDialog( name );
		System.Action delete = () => DeleteFile( name );
		row.AddChild( new SuperuserIconButton( "edit", SuperuserLocale.Text( "Rename file" ), "", rename ) );
		row.AddChild( new SuperuserIconButton( "delete", SuperuserLocale.Text( "Delete file" ), "", delete ) );
	}

	public void SelectFile()
	{
		_tabs.Set( _project.Active, false );
		_reveal = _cells[_project.Active];
		foreach ( var name in _rows.Keys ) _rows[name].SetClass( "active", name == _project.Active );
		Size( true );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _reveal is null || _reveal.Box.Rect.Width <= 0f ) return;
		_nav.ScrollIntoView( _reveal.Box.Rect );
		_tree.ScrollIntoView( _rows[_project.Active].Box.Rect );
		_reveal = null;
	}

	public void Size( bool switched )
	{
		try
		{
			if ( switched || _otherBytes < 0 )
			{
				_otherBytes = -1;
				_otherBytes = _project.Bytes( false );
			}
			var bytes = _otherBytes + _project.Bytes( true );
			_size.Text = bytes + " / " + SBCompiler.MaximumBytes + " B  ·  " + _project.Files.Count + "/" + SBCompiler.MaximumFiles;
			_size.SetClass( "error", bytes > SBCompiler.MaximumBytes );
		}
		catch ( Exception )
		{
			_size.Text = SuperuserLocale.Text( "Invalid UTF-8 text" );
			_size.AddClass( "error" );
		}
	}

	void FileDialog( string old )
	{
		if ( _project.Registry || !SBClient.Allowed( this ) ) return;
		var generation = _generation;
		var title = SuperuserLocale.Text( old == "" ? "New File" : "Rename file" );
		var modal = SuperuserModal.Open( this, "sm", title, SuperuserLocale.Text( "Start with a letter. Use a–z, 0–9, - or _." ) );
		var field = SuperuserSearchInput.Plain( modal.Body, "events.sbreen", "", 47 );
		field.Text = old;
		var message = modal.Body.AddChild( new Sandbox.UI.Label( "", "modal-text" ) );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "ghost", cancel );
		System.Action apply = () =>
		{
			if ( IsDeleting || Parent is null || generation != _generation || !SBClient.Allowed( this ) || _project.Registry ) return;
			var name = SBStudioProject.FileName( field.Text ?? "" );
			if ( name == "" ) { message.Text = SuperuserLocale.Text( "Enter a valid name of up to 40 characters." ); return; }
			if ( name == old ) { modal.Close(); return; }
			if ( _project.Files.ContainsKey( name ) ) { message.Text = SuperuserLocale.Text( "This file already exists." ); return; }
			if ( old == "" && _project.Files.Count >= SBCompiler.MaximumFiles ) return;
			_sync();
			_project.Files[name] = old == "" ? "" : _project.Files[old];
			if ( old != "" )
			{
				_project.Files.Remove( old );
				if ( _project.Carets.ContainsKey( old ) ) _project.Carets[name] = _project.Carets[old];
				_project.Carets.Remove( old );
			}
			modal.Close();
			Changed( name );
		};
		modal.AddAction( title, "secondary", apply );
		System.Func<string, bool> enter = key =>
		{
			if ( key != "enter" && key != "pad_enter" ) return false;
			apply();
			return true;
		};
		field.Keys = enter;
		field.Focus();
	}

	void DeleteFile( string name )
	{
		var generation = _generation;
		System.Action remove = () =>
		{
			if ( IsDeleting || Parent is null || generation != _generation || !SBClient.Allowed( this ) || _project.Registry ) return;
			_sync();
			_project.Files.Remove( name );
			_project.Carets.Remove( name );
			Changed( name == _project.Active ? SBStudioProject.Main : _project.Active );
		};
		SuperuserModal.Confirm( this, SuperuserLocale.Text( "Delete file?" ), name, SuperuserLocale.Text( "Delete" ), remove );
	}

	void Changed( string name )
	{
		_project.Changed();
		_project.Active = "";
		Rebuild( _project );
		_switch( name );
	}
}
