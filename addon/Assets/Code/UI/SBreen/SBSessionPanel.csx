/// <summary>The owner can act while the admin menu has focus. This display never captures gameplay input.</summary>
public sealed class SBSessionPanel : Sandbox.UI.Panel
{
	SuperuserMenuRoot _root;
	Sandbox.UI.Label _clock;
	Sandbox.UI.Label _names;
	Sandbox.UI.Panel _tools;
	SuperuserDropdown _picker;
	SuperuserIconButton _fold;
	List<string> _ids = new List<string>();
	string[] _actions;
	string _module;
	float _started;
	int _second = -1;
	bool _open;
	bool _folded;
	string _section = "";
	int _access = -1;

	public void Build( SuperuserMenuRoot root, string module, string title, string people, string actions, float started )
	{
		_root = root;
		_module = module;
		_started = started;
		_actions = actions == "" ? new string[0] : actions.Split( ',' );
		StyleSheet.Load( "/Code/UI/SBreen/SBSessionPanel.scss" );
		AddClass( "sb-session-panel ui-card" );
		var head = AddChild<Sandbox.UI.Panel>( "session-header" );
		SuperuserText.Clip( head.AddChild( new Sandbox.UI.Label( title, "session-title" ) ) );
		_clock = head.AddChild( new Sandbox.UI.Label( "", "session-timer" ) );
		System.Action toggle = () => { _folded = !_folded; Display(); };
		_fold = head.AddChild( new SuperuserIconButton( "chevron-up", "", "", toggle ) );
		_names = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "session-names" ) ) );
		foreach ( var id in people.Split( ',' ) ) if ( id != "" ) _ids.Add( id );
		_tools = AddChild<Sandbox.UI.Panel>( "session-tools" );
		Display();
	}

	string Person( string id )
	{
		var entry = SuperuserLogActions.Online( _root.Data, id );
		return entry is null ? id : entry.Name;
	}

	SuperuserCommandDescriptor Find( string name )
	{
		var data = _root.Data;
		if ( data.CommandInfo( name ).Module != _module ) return null;
		foreach ( var command in data.Commands() )
			if ( command.Name == name && SuperuserMenuCommandPages.Allowed( data, command ) ) return command;
		return null;
	}

	void Display()
	{
		if ( _root.IsOpen && _root.Current == "logs" && (!_open || _section != _root.Current) ) _folded = true;
		_open = _root.IsOpen;
		_section = _root.Current;
		SetClass( "folded", _folded && _open );
		_access = _root.Data.LogAccessVersion;
		_fold.SetClass( "hidden", !_open );
		_fold.SetIcon( _folded ? "chevron-down" : "chevron-up" );
		var expanded = _open && !_folded;
		var names = new List<string>();
		foreach ( var id in _ids ) names.Add( Person( id ) );
		_names.Text = string.Join( ", ", names );
		_names.SetClass( "hidden", _open || names.Count == 0 );
		_tools.SetClass( "hidden", !expanded );
		var previous = _picker is null ? "" : _picker.Value;
		if ( _picker is not null ) _picker.Close();
		_picker = null;
		_tools.DeleteChildren( true );
		if ( !expanded ) return;
		if ( _ids.Count > 0 )
		{
			_picker = _tools.AddChild( new SuperuserDropdown() );
			for ( int i = 0; i < _ids.Count; i++ ) _picker.AddWithHint( _ids[i], names[i], _ids[i] );
			_picker.Set( _ids.Contains( previous ) ? previous : _ids[0], false );
		}
		var buttons = _tools.AddChild<Sandbox.UI.Panel>( "session-buttons" );
		foreach ( var action in _actions )
		{
			var parts = action.Split( ':' );
			if ( parts.Length != 3 || Find( parts[1] ) is null || parts[2] == "member" && _picker is null ) continue;
			System.Action clicked = () => { InvokeAction( parts[1], parts[2] ); };
			buttons.AddChild( new SuperuserButton( parts[0], "secondary", clicked ) );
		}
		buttons.SetClass( "hidden", buttons.ChildrenCount == 0 );
	}

	void InvokeAction( string name, string mode )
	{
		if ( !_root.IsOpen || IsDeleting || Parent != _root || SuperuserLayer.AnyOpen( _root ) ) return;
		var command = Find( name );
		if ( command is null ) return;
		var values = new List<string>();
		if ( mode == "member" )
		{
			if ( _picker is null || !_ids.Contains( _picker.Value ) ) return;
			values.Add( _picker.Value );
		}
		SuperuserCommandForm.Open( this, command, values, null, mode != "add" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _root is null ) return;
		if ( _open != _root.IsOpen || _section != _root.Current || _access != _root.Data.LogAccessVersion ) Display();
		SetClass( "hidden", _root.Shape is not null && _root.Shape.Editing );
		var elapsed = Math.Max( 0, (int)(RealTime.Now - _started) );
		if ( _second == elapsed ) return;
		_second = elapsed;
		_clock.Text = (elapsed / 60).ToString( "00" ) + ":" + (elapsed % 60).ToString( "00" );
	}

	public void Close()
	{
		if ( _picker is not null ) _picker.Close();
		Delete( true );
	}
}
