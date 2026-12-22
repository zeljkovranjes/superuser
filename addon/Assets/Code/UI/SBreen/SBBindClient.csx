/// <summary>Each shortcut is local to this account. Native actions and the player's two admin keys always win.</summary>
public sealed class SBBindClient
{
	SBMenuService _service;
	SBMenuChoice _waiting;
	List<SBMenuChoice> _keys = new List<SBMenuChoice>();
	HashSet<string> _taken = new HashSet<string>();
	int _revision = -1;
	public string Message = "";
	public List<SBMenuChoice> Keys => _keys;

	public static bool Available( string normalized ) => SBBindKeys.Allowed( normalized ) && normalized != SuperuserMenuKey.Key()
		&& normalized != SuperuserCommandBarKey.Key() && Input.Keyboard.GetBoundActions( new string[] { normalized } ).Count == 0;

	static string Name( SBMenuChoice choice ) => "bind/" + Connection.Local.SteamId.ToString() + "/" + choice.Module + "/" + choice.Id;

	public void Changed()
	{
		if ( _waiting is not null ) Input.Keyboard.CancelCapture();
		_waiting = null;
		_revision = -1;
		_keys.Clear();
		Message = "";
	}

	void Load( SBMenuService service )
	{
		_service = service;
		_revision = service.Revision;
		_keys.Clear();
		_taken.Clear();
		// Explicit choices beat defaults. Two defaults competing for a key use discovery order.
		for ( var pass = 0; pass < 2; pass++ ) foreach ( var choice in service.Choices )
		{
			if ( choice.Kind != "bind.key" ) continue;
			var saved = SuperuserUiMemory.Get( Name( choice ), "default" );
			if ( (saved == "default") != (pass == 1) ) continue;
			choice.Key = pass == 1 ? choice.Group : saved;
			choice.Conflict = choice.Key != "" && (!Available( choice.Key ) || !_taken.Add( choice.Key ));
			_keys.Add( choice );
		}
	}

	public void Frame( SBMenuService service )
	{
		if ( _revision != service.Revision ) Load( service );
		if ( _keys.Count == 0 || _waiting is not null || !SBMenuGuard.KeyInput( service.Hub.Gui.Suspended, service.Hub.Gui.Typing, Mouse.Visible )
			|| Game.IsPaused || Game.IsMainMenuVisible || Game.IsOnMenu || SBChatScreen.IsTyping( service.Hub.Scene ) || Input.Keyboard.Down( "ctrl" ) || Input.Keyboard.Down( "alt" ) ) return;
		foreach ( var choice in _keys )
		{
			if ( choice.Key == "" || !Input.Keyboard.Pressed( choice.Key ) ) continue;
			if ( choice.Conflict || !Available( choice.Key ) ) { service.Revision++; return; }
			choice.Click();
			return;
		}
	}

	public void Capture( SBMenuChoice choice )
	{
		if ( _waiting is not null || !_keys.Contains( choice ) || _service.Hub.Gui.Suspended ) return;
		_waiting = choice;
		Input.Keyboard.Capture( Captured );
	}

	void Captured( IReadOnlyList<string> keys )
	{
		var choice = _waiting;
		_waiting = null;
		if ( choice is null || !_keys.Contains( choice ) || keys.Count == 0 ) return;
		if ( keys.Count == 1 ) Set( choice, SuperuserMenuKey.Normalize( keys[0] ) );
		else { Message = "Choose a single key"; _service.Revision++; }
	}

	public void Set( SBMenuChoice choice, string key )
	{
		if ( !_keys.Contains( choice ) || _service.Hub.Gui.Suspended ) return;
		Message = "";
		if ( key != "" && (!Available( key ) || _taken.Contains( key ) && (choice.Key != key || choice.Conflict)) )
			Message = "Key reserved or already in use";
		else
		{
			SuperuserUiMemory.Set( Name( choice ), key );
			SuperuserUiMemory.Flush( true );
		}
		_service.Revision++;
	}
}
