/// <summary>A command can return a private, sortable table to its caller. Cells are plain text, never commands or panel names.</summary>
public sealed class SBEvidencePanel : Sandbox.UI.Panel
{
	SuperuserMenuRoot _root;
	SuperuserWindow _window;
	string _permission;
	int _version;

	// The same packed-row parser that text.pack/text.part expose to the VM, including their count and length limits.
	static int Size( List<SBValue> row, string value )
	{
		row[0] = SBDataValue.Text( value );
		return (int)SuperuserArgumentParser.ReadInteger( SBDataText.Call( "text.parts", row ).Text );
	}

	static string Cell( List<SBValue> row, int index )
	{
		row[1] = SBDataValue.Int( index );
		return SBDataText.Call( "text.part", row ).Text;
	}

	public static bool Present( SBInstance script, List<SBValue> args )
	{
		var caller = script.Caller;
		var permission = script.Permission;
		if ( !SBDataValue.LocalPermission( script.Program, permission ) ) return false;
		var title = SBChatText.Clean( args[0].Text, 72 ).Trim();
		var columns = args[1].Text;
		var packed = args[2].Text;
		if ( title == "" || columns.Length > 384 || packed.Length > SBVm.MaximumText || !script.SpendSignal() ) return false;
		var row = new List<SBValue> { null, null };
		var width = Size( row, columns );
		if ( width < 1 || width > 8 ) return false;
		var sheet = new List<SBValue> { null, null };
		var count = Size( sheet, packed );
		if ( count < 0 ) return false;
		for ( int i = 0; i < count; i++ )
			if ( Size( row, Cell( sheet, i ) ) != width ) return false;
		var hub = SBHub.Find();
		if ( hub is null ) return false;
		using ( Rpc.FilterInclude( caller ) ) hub.EvidenceTable( permission, title, columns, packed );
		return true;
	}

	static bool Allowed( SuperuserMenuData data, string permission )
	{
		if ( !data.Has( permission ) || !data.Has( SuperuserPermissions.AuditRead ) ) return false;
		foreach ( var module in data.Modules() )
			if ( module.Running && permission.StartsWith( module.Id + "." ) ) return true;
		return false;
	}

	public static void Show( Scene scene, string permission, string title, string columns, string packed )
	{
		foreach ( var menu in scene.GetAllComponents<SuperuserMenu>() )
		{
			if ( !menu.IsValid() || !Allowed( menu.Data, permission ) || !menu.OpenNow() ) continue;
			var root = menu.Root;
			foreach ( var panel in root.Descendants )
				if ( panel is SBEvidencePanel previous ) { previous._window.Delete( true ); break; }
			var window = root.AddChild( new SuperuserWindow( permission.Split( '.' )[0] + " · " + title, "superuser/windows/sbreen-table.json", 480f, 260f, 850f, 510f, true ) );
			window.AddClose( () => window.Delete( true ) );
			window.AddChild( new SBEvidencePanel { _root = root, _window = window, _permission = permission, _version = root.Data.Version() } );
			var table = window.Body.AddChild( new SuperuserTable() );
			var row = new List<SBValue> { null, null };
			var width = Size( row, columns );
			for ( int c = 0; c < width; c++ ) table.AddColumn( SBChatText.Clean( Cell( row, c ), 48 ), 0f, true, false );
			var sheet = new List<SBValue> { null, null };
			var count = Size( sheet, packed );
			var rows = new List<SuperuserTableRow>( count );
			for ( int i = 0; i < count; i++ )
			{
				var item = new SuperuserTableRow { Key = i.ToString() };
				row[0] = SBDataValue.Text( Cell( sheet, i ) );
				for ( int c = 0; c < width; c++ ) item.Cells.Add( SBChatText.Clean( Cell( row, c ), 1024 ) );
				rows.Add( item );
			}
			table.SetRows( rows );
			root.Adopt( window );
			return;
		}
	}

	public override void Tick()
	{
		base.Tick();
		if ( _version == _root.Data.Version() ) return;
		_version = _root.Data.Version();
		if ( !Allowed( _root.Data, _permission ) ) _window.Delete( true );
	}
}
