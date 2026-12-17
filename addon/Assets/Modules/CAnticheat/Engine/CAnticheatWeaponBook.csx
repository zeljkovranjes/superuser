/// <summary>
/// CAnticheat's weapons on the host: the owner's choices per pack and per weapon (<see cref="CAnticheatWeapons"/>,
/// saved in canticheat.weapons), the weapons this server has (<see cref="CAnticheatWeaponList"/>: the game mounts'
/// tagged weapons and what <see cref="CAnticheatWeaponFinder"/>s list, looked for again at most every 10 minutes
/// while staff open the list; and every weapon players hold or fire, kept in canticheat.weaponseen), what the shot
/// checks make of a weapon (<see cref="Exempt"/>, <see cref="Judged"/>), the menu list canticheat.weapons and
/// /acweapon. A choices file it can't read decides nothing: the two list settings work as before.
/// </summary>
public sealed class CAnticheatWeaponBook
{
	public const string ListName = "canticheat.weapons";
	public const string CommandName = "acweapon";
	const string ChoicesFile = "canticheat.weapons";
	const string SeenFile = "canticheat.weaponseen";
	const string Problem = "canticheat.weapons";
	const double ScanSeconds = 5.0;
	const double SaveSeconds = 15.0;
	const double FindSeconds = 600.0;
	const double PushSeconds = 1.0;
	const int MostScanned = 256;
	const int MostMounts = 64;
	const int MostLoaders = 16384;
	const int PerTick = 512;
	const int MostFinders = 16;
	const int MostFound = 4096;
	const int MostGuesses = 512;
	const long SliceTicks = 10000L;
	// /acweapon's suggestions: few enough to ride in every staff member's command list
	const int MostNames = 128;
	const int MostHint = 60;
	const double NamesSeconds = 10.0;

	CAnticheatWeapons _choices = new CAnticheatWeapons();
	CAnticheatWeaponList _list = new CAnticheatWeaponList();
	Dictionary<string, string> _guesses = new Dictionary<string, string>();
	// Why the choices can't be changed ("" when they can): a choices file this version can't read and couldn't set aside
	string _locked = "";
	int _savedSeen;
	int _shownList = -1;
	int _shownChoices = -1;
	string _shownExempt = "";
	string _shownJudged = "";
	double _scannedAt = -100.0;
	double _savedAt = -100.0;
	double _foundAt = -1000.0;
	// The first tick after a start: the game's weapons are looked for a moment later, so /acweapon suggests them and
	// bans know their packs without anyone opening the window first
	double _startedAt = -1.0;
	const double FirstFindSeconds = 5.0;
	double _pushedAt = -100.0;
	bool _finding;
	Sandbox.Mounting.MountInfo[] _mounts;
	int _mount;
	List<Sandbox.Mounting.ResourceLoader> _loaders;
	int _next;
	string _mountIdent = "";
	string _mountTitle = "";
	double _namedAt = -100.0;
	int _namedList = -1;
	int _namedChoices = -1;

	/// <summary>/acweapon: changes a weapon's or a pack's choice (admin.settings.edit, like CAnticheat's settings).</summary>
	public static SuperuserCommandDescriptor Descriptor()
	{
		return new SuperuserCommandDescriptor( CommandName, SuperuserPermissions.SettingsEdit,
				"Set how CAnticheat treats a weapon or a pack of weapons (a whole game mount): full checks, basic checks, ignored, banned, or back to default.", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Text( "target", "A weapon's name in CAnticheat's weapon lists (mp5), pack:<pack> (pack:mount.hl2), or all (with default) to forget every choice." ) )
			.Argument( SuperuserArgumentDescriptor.Choice( "state", "full (every shot check), basic (rule checks only, no statistics), ignored (no shot check), banned (not allowed on the server) or default.",
				new List<string> { "full", "basic", "ignored", "banned", "default" } ) );
	}

	/// <summary>Reads the saved choices and the weapons players were seen with (at start).</summary>
	public void Load()
	{
		_locked = "";
		_choices = ReadChoices();
		_list = new CAnticheatWeaponList();
		_guesses.Clear();
		ReadSeen();
		Regroup();
		_savedSeen = _list.SeenVersion;
		_namedList = -1;
		_namedChoices = -1;
		_foundAt = -1000.0;
		_startedAt = -1.0;
		_finding = false;
	}

	CAnticheatWeapons ReadChoices()
	{
		string text;
		try
		{
			text = Superuser.ModuleRead( ChoicesFile );
		}
		catch ( Exception e )
		{
			Lock( "the file couldn't be read: " + e.Message );
			return new CAnticheatWeapons();
		}

		if ( text is null ) return new CAnticheatWeapons();
		try
		{
			var read = CAnticheatWeapons.Read( text );
			if ( read.Skipped > 0 ) Log.Warning( $"CAnticheat: {read.Skipped} weapon choice(s) couldn't be read and were left out; those weapons follow the settings." );
			return read;
		}
		catch ( Exception e )
		{
			SetAside( text, e.Message );
			return new CAnticheatWeapons();
		}
	}

	// A choices file this version can't read: a newer version's stays and locks the choices; a damaged one is moved to
	// superuser/damaged/modules/canticheat/ (or locks them when it can't be). Either way the settings decide alone
	void SetAside( string text, string why )
	{
		JsonObject root = null;
		try
		{
			root = JsonNode.Parse( text ) as JsonObject;
		}
		catch ( Exception )
		{
			root = null;
		}

		var newer = root is not null && root["kind"] is JsonValue && root["kind"].ToJsonString() == "\"" + CAnticheatWeapons.Kind + "\"";
		if ( newer )
		{
			Lock( why );
			return;
		}

		var problem = Superuser.ModuleKeepDamaged( ChoicesFile, text );
		if ( problem is null ) problem = Superuser.ModuleDelete( ChoicesFile );
		if ( problem is not null )
		{
			Lock( why + " It couldn't be set aside: " + problem );
			return;
		}

		Log.Warning( $"CAnticheat: the weapon choices couldn't be read ({why}); the file was moved to superuser/damaged/modules/canticheat/ and the weapon settings decide alone." );
	}

	void Lock( string why )
	{
		_locked = why;
		Log.Warning( "CAnticheat: the weapon choices are left as they are and not used: " + why );
		Superuser.MenuProblem( Problem, "canticheat.view", "amber", "CAnticheat: the weapon choices couldn't be read",
			"Only the weapon settings decide until it is fixed: " + why, CAnticheatSettings.Module, "" );
	}

	void ReadSeen()
	{
		try
		{
			var text = Superuser.ModuleRead( SeenFile );
			if ( text is null ) return;
			var skipped = _list.ReadSeen( text );
			if ( skipped > 0 ) Log.Warning( $"CAnticheat: {skipped} remembered weapon(s) couldn't be read and were left out." );
		}
		catch ( Exception e )
		{
			// Only a list of what was seen: it fills again as players use their weapons
			_list = new CAnticheatWeaponList();
			Log.Warning( "CAnticheat: the remembered weapons couldn't be read and start again: " + e.Message );
		}
	}

	/// <summary>Writes what players were seen with when it changed (at most every 15 s, or now with <paramref name="force"/>).</summary>
	public void Save( double now, bool force )
	{
		if ( _list.SeenVersion == _savedSeen || (!force && now - _savedAt < SaveSeconds) ) return;
		_savedAt = now;
		var version = _list.SeenVersion;
		var problem = Superuser.ModuleWrite( SeenFile, _list.WriteSeen() );
		if ( problem is null ) _savedSeen = version;
		else Log.Warning( "CAnticheat: the remembered weapons weren't saved: " + problem );
	}

	/// <summary>
	/// Every frame on the host: notes the weapons players carry (every few seconds while CAnticheat is on), goes on
	/// looking for the game's weapons, saves, and tells staff showing the list that it changed.
	/// </summary>
	public void Tick( Scene scene, CAnticheatSettings settings, double now )
	{
		if ( scene is not null && settings.On && now - _scannedAt >= ScanSeconds )
		{
			_scannedAt = now;
			Scan( scene );
		}

		if ( _startedAt < 0 ) _startedAt = now;
		if ( !_finding && _foundAt < 0 && now - _startedAt >= FirstFindSeconds ) Begin( now );
		if ( _finding ) Step();
		Save( now, false );
		Push( now );
		Name( now );
	}

	// /acweapon's target suggests the packs and weapons the list knows, with what each is, to staff who may run it (the
	// command list goes only to them). Sent again when they changed, at most every 10 s
	void Name( double now )
	{
		if ( now - _namedAt < NamesSeconds || (_namedList == _list.Version && _namedChoices == _choices.Version) ) return;
		_namedAt = now;
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State is null ) return;
		var command = host.State.Dispatcher.Find( CommandName );
		if ( command is null ) return;
		_namedList = _list.Version;
		_namedChoices = _choices.Version;
		var values = new List<string>();
		var hints = new List<string>();
		_list.Suggestions( _choices, MostNames, values, hints );
		for ( int i = 0; i < hints.Count; i++ )
			if ( hints[i].Length > MostHint ) hints[i] = hints[i].Substring( 0, MostHint );
		command.Arguments[0].SuggestNames( values, hints );
		host.State.Menu.Changed();
	}

	// Each weapon a player carries (its root has a network owner) is noted as held now
	void Scan( Scene scene )
	{
		var now = CAnticheatModule.UnixNow();
		var looked = 0;
		foreach ( var weapon in scene.GetAllComponents<BaseCombatWeapon>() )
		{
			if ( ++looked > MostScanned ) break;
			if ( weapon is null || !weapon.IsValid() ) continue;
			var holder = weapon.GameObject.Root;
			if ( holder.Network.Owner is null ) continue;
			Saw( weapon.GameObject, now, false );
		}
	}

	/// <summary>A player's weapon fired (on the host): noted as fired now.</summary>
	public void Fired( GameObject weapon )
	{
		Saw( weapon, CAnticheatModule.UnixNow(), true );
	}

	void Saw( GameObject weapon, long now, bool fired )
	{
		if ( weapon is null || !weapon.IsValid() ) return;
		var source = weapon.PrefabInstanceSource ?? "";
		var key = CAnticheatWeapons.KeyOf( source, weapon.Name );
		var known = _list.Find( key );
		if ( known is not null )
		{
			if ( fired || now - known.Seen >= 60L ) _list.Saw( key, source, known.Pack, "", now, fired );
			return;
		}

		var pack = Mounted( CAnticheatWeapons.GuessPack( key, source ) );
		_list.Saw( key, source, pack, pack.StartsWith( "mount." ) ? MountTitle( source == "" ? "mount://" + pack.Substring( 6 ) : source ) : "", now, fired );
	}

	// A name group whose word is a game mount's ident ("dnf_flamethrower" while a mount "dnf" is installed) is that
	// mount: the weapon is said to come from it. Otherwise the group stays (the game doesn't say where it comes from)
	static string Mounted( string pack )
	{
		if ( !pack.StartsWith( "name." ) ) return pack;
		var word = pack.Substring( 5 );
		try
		{
			return Sandbox.Mounting.Directory.Get( word ) is null ? pack : CAnticheatWeapons.PackId( "mount", word );
		}
		catch ( Exception )
		{
			return pack;
		}
	}

	// Weapons remembered in a name group that turned out to be a mount's go under the mount
	void Regroup()
	{
		var packs = _list.PackIds();
		for ( int i = 0; i < packs.Count && i < CAnticheatWeaponList.MostPacks; i++ )
		{
			var mount = Mounted( packs[i] );
			if ( mount == packs[i] ) continue;
			_list.Regroup( packs[i], mount, MountTitle( "mount://" + mount.Substring( 6 ) ) );
			Carry( packs[i], mount );
		}

		var chosen = _choices.Packs();
		for ( int i = 0; i < chosen.Count && i < CAnticheatWeapons.MostPacks; i++ )
		{
			var mount = Mounted( chosen[i] );
			if ( mount != chosen[i] ) Carry( chosen[i], mount );
		}
	}

	// The group's choice (a ban of "dnf_* weapons") goes with its weapons to the mount, unless the mount has its own
	void Carry( string from, string to )
	{
		var choice = _choices.PackChoice( from );
		if ( _locked != "" || choice == "" || _choices.PackChoice( to ) != "" ) return;
		_choices.SetPack( to, choice );
		_choices.SetPack( from, "" );
		var problem = Superuser.ModuleWrite( ChoicesFile, _choices.Write() );
		if ( problem is not null ) Log.Warning( "CAnticheat: the weapon choices weren't saved after a pack moved to its mount: " + problem );
	}

	// The title of the game a mount:// path comes from ("" when it isn't one, or the game isn't there)
	static string MountTitle( string source )
	{
		if ( !source.StartsWith( "mount://" ) ) return "";
		var end = source.IndexOf( '/', 8 );
		var ident = end < 0 ? source.Substring( 8 ) : source.Substring( 8, end - 8 );
		try
		{
			var game = Sandbox.Mounting.Directory.Get( ident );
			return game is null ? ident : game.Title ?? ident;
		}
		catch ( Exception )
		{
			return ident;
		}
	}

	// Staff showing the list hear it changed: the weapons, the choices or the two weapon settings (at most once a second)
	void Push( double now )
	{
		if ( now - _pushedAt < PushSeconds ) return;
		_pushedAt = now;
		var exempt = Superuser.SettingValue( "canticheat.weapons.exempt" ) ?? "";
		var judged = Superuser.SettingValue( "canticheat.weapons.judged" ) ?? "";
		if ( _shownList == _list.Version && _shownChoices == _choices.Version && _shownExempt == exempt && _shownJudged == judged ) return;
		_shownList = _list.Version;
		_shownChoices = _choices.Version;
		_shownExempt = exempt;
		_shownJudged = judged;
		Superuser.MenuChanged( ListName );
	}

	// ---- What the shot checks make of a weapon

	/// <summary>Whether no shot check may look at the weapon (<paramref name="key"/> from its prefab <paramref name="source"/>).</summary>
	public bool Exempt( string key, string source, CAnticheatSettings settings )
	{
		if ( settings.ExemptWeapons.Contains( key ) ) return true;
		if ( _choices.Count == 0 ) return false;
		return _choices.Exempt( key, PackOf( key, source ), settings.ExemptWeapons, settings.JudgedWeapons );
	}

	/// <summary>Whether any pack or weapon is banned (the ban check has nothing to do otherwise).</summary>
	public bool AnyBanned() => _choices.AnyBanned();

	/// <summary>Whether the weapon is banned on this server (its own choice, else its pack's).</summary>
	public bool Banned( string key, string source )
	{
		if ( !_choices.AnyBanned() ) return false;
		return _choices.IsBanned( key, PackOf( key, source ) );
	}

	/// <summary>Whether statistical shot checks may judge the weapon.</summary>
	public bool Judged( string key, string source, CAnticheatSettings settings )
	{
		if ( _choices.Count == 0 ) return !settings.ExemptWeapons.Contains( key ) && settings.JudgedWeapons.Contains( key );
		return _choices.Judged( key, PackOf( key, source ), settings.ExemptWeapons, settings.JudgedWeapons );
	}

	// The weapon's pack: where the list has it, else a guess from its path and name (remembered for a while)
	string PackOf( string key, string source )
	{
		var pack = _list.PackOf( key );
		if ( pack is not null ) return pack;
		if ( _guesses.ContainsKey( key ) ) return _guesses[key];
		pack = Mounted( CAnticheatWeapons.GuessPack( key, source ) );
		if ( _guesses.Count < MostGuesses ) _guesses[key] = pack;
		return pack;
	}

	// ---- Looking for the game's weapons: the finders at once, then the mounts' tagged prefabs a slice a frame

	/// <summary>canticheat.weapons for the menu (the host checked canticheat.view): starts looking again when it is old.</summary>
	public string Page( CAnticheatSettings settings, string key, string search, int page )
	{
		var now = RealTime.NowDouble;
		if ( !_finding && now - _foundAt >= FindSeconds ) Begin( now );
		return _list.Page( _choices, settings.ExemptWeapons, settings.JudgedWeapons, key ?? "", search ?? "", Math.Max( 0, page ) );
	}

	void Begin( double now )
	{
		_foundAt = now;
		_finding = true;
		_mount = 0;
		_loaders = null;
		_next = 0;
		Finders();
		try
		{
			_mounts = Sandbox.Mounting.Directory.GetAll();
		}
		catch ( Exception e )
		{
			_mounts = null;
			Log.Warning( "CAnticheat: the game mounts' weapons can't be listed: " + e.Message );
		}
	}

	void Finders()
	{
		var found = new JsonArray();
		var looked = 0;
		foreach ( var type in TypeLibrary.GetTypes<CAnticheatWeaponFinder>() )
		{
			if ( ++looked > MostFinders ) break;
			var name = type.ToString();
			if ( name == "CAnticheatWeaponFinder" ) continue;
			try
			{
				var finder = TypeLibrary.Create<CAnticheatWeaponFinder>( name );
				if ( finder is not null ) finder.Find( found, MostFound );
			}
			catch ( Exception e )
			{
				Log.Warning( $"CAnticheat: the weapon finder {name} failed: {e.Message}" );
			}
		}

		for ( int i = 0; i < found.Count && i < MostFound; i++ )
		{
			var row = found[i] as JsonObject;
			if ( row is null ) continue;
			var pack = Mounted( Word( row, "pack" ) );
			var title = pack == Word( row, "pack" ) ? Word( row, "packTitle" ) : MountTitle( "mount://" + pack.Substring( 6 ) );
			_list.Found( Word( row, "key" ), Word( row, "title" ), Word( row, "path" ), Word( row, "icon" ), pack, title );
		}
	}

	static string Word( JsonObject row, string name )
	{
		var value = row[name] as JsonValue;
		if ( value is null ) return "";
		try
		{
			return value.GetValue<string>();
		}
		catch ( Exception )
		{
			return "";
		}
	}

	// A slice of the mounts' prefabs (about 1 ms); a mount not indexed yet is left for the next look
	void Step()
	{
		var until = DateTime.UtcNow.Ticks + SliceTicks;
		try
		{
			for ( int i = 0; i < PerTick; i++ )
			{
				if ( _loaders is null && !NextMount() )
				{
					_finding = false;
					return;
				}

				if ( _next >= _loaders.Count )
				{
					_loaders = null;
					continue;
				}

				Loader( _loaders[_next++] );
				if ( DateTime.UtcNow.Ticks >= until ) return;
			}
		}
		catch ( Exception e )
		{
			_finding = false;
			_loaders = null;
			Log.Warning( "CAnticheat: looking through the game mounts' weapons failed: " + e.Message );
		}
	}

	bool NextMount()
	{
		while ( _mounts is not null && _mount < _mounts.Length && _mount < MostMounts )
		{
			var info = _mounts[_mount++];
			if ( !info.Mounted ) continue;
			var game = Sandbox.Mounting.Directory.Get( info.Ident );
			if ( game is null || !game.IsIndexed ) continue;
			_mountIdent = info.Ident ?? "";
			_mountTitle = info.Title ?? "";
			_loaders = game.GetAll( Sandbox.Mounting.ResourceType.PrefabFile ).Take( MostLoaders ).ToList();
			_next = 0;
			return true;
		}

		return false;
	}

	// A mounted game's prefab it tags as a weapon (Sandbox's spawn menu lists those under the game)
	void Loader( Sandbox.Mounting.ResourceLoader loader )
	{
		if ( loader is null || loader.Flags.Contains( Sandbox.Mounting.ResourceFlags.DeveloperOnly ) || !loader.Tags.Contains( "weapon" ) ) return;
		var path = loader.Path ?? "";
		var key = CAnticheatWeapons.KeyOf( path, "" );
		_list.Found( key, CAnticheatWeaponList.TitleOf( key ), path, "", CAnticheatWeapons.PackId( "mount", _mountIdent ), _mountTitle );
	}

	// ---- /acweapon <target> <state>

	/// <summary>Runs /acweapon (the host checked admin.settings.edit): one weapon, one pack, or every choice back to default.</summary>
	public void Run( CAnticheatSettings settings )
	{
		var target = (Superuser.ArgText( "target" ) ?? "").Trim().ToLowerInvariant();
		var word = (Superuser.ArgText( "state" ) ?? "").Trim().ToLowerInvariant();
		var state = word == "default" ? "" : word;
		if ( _locked != "" )
		{
			Superuser.Refuse( "failed", "CAnticheat's weapon choices can't be changed until their file is fixed: " + _locked );
			return;
		}

		if ( target == "all" )
		{
			Forget( state );
			return;
		}

		var pack = target.StartsWith( "pack:" );
		var id = pack ? target.Substring( 5 ) : target;
		var problem = Check( pack, id );
		if ( problem is not null )
		{
			Superuser.Refuse( problem == "notfound" ? "notfound" : "invalid", problem == "notfound" ? $"CAnticheat knows no weapon pack '{id}'." : problem );
			return;
		}

		var old = pack ? _choices.PackChoice( id ) : _choices.WeaponChoice( id );
		if ( old == state )
		{
			Superuser.Refuse( "nochange", $"{Name( pack, id )} is already set to {Words( state )}." );
			return;
		}

		Change( pack, id, state, old, settings );
	}

	string Check( bool pack, string id )
	{
		if ( pack && !CAnticheatWeapons.IsPack( id ) ) return "A pack is written pack:<pack>, e.g. pack:mount.hl2.";
		if ( !pack && !CAnticheatWeapons.IsName( id ) ) return "That isn't a weapon name: lower case, no commas, quotes or backslashes, at most 96 characters.";
		if ( pack && _list.Pack( id ) is null && _choices.PackChoice( id ) == "" ) return "notfound";
		return null;
	}

	void Change( bool pack, string id, string state, string old, CAnticheatSettings settings )
	{
		var problem = pack ? _choices.SetPack( id, state ) : _choices.SetWeapon( id, state );
		if ( problem is not null )
		{
			Superuser.Refuse( "invalid", problem );
			return;
		}

		problem = Superuser.ModuleWrite( ChoicesFile, _choices.Write() );
		if ( problem is not null )
		{
			if ( pack ) _choices.SetPack( id, old );
			else _choices.SetWeapon( id, old );
			Superuser.Refuse( "failed", "The weapon choice wasn't saved: " + problem );
			return;
		}

		Superuser.Undo( CommandName + " " + SuperuserSettingActions.Quote( pack ? "pack:" + id : id ) + " " + (old == "" ? "default" : old) );
		Superuser.Reply( $"{Name( pack, id )}: {Words( state )}." + (pack ? "" : Note( id, settings )) );
		Superuser.MenuChanged( ListName );
	}

	// "every choice back to default" (Undo puts back up to eight of them; more can't be undone)
	void Forget( string state )
	{
		if ( state != "" )
		{
			Superuser.Refuse( "invalid", "all only goes with default: /acweapon all default forgets every weapon choice." );
			return;
		}

		if ( _choices.Count == 0 )
		{
			Superuser.Refuse( "nochange", "No pack or weapon has a choice of its own." );
			return;
		}

		var before = _choices.Write();
		var undo = Undoing();
		_choices.Clear();
		var problem = Superuser.ModuleWrite( ChoicesFile, _choices.Write() );
		if ( problem is not null )
		{
			_choices = CAnticheatWeapons.Read( before );
			Superuser.Refuse( "failed", "The weapon choices weren't saved: " + problem );
			return;
		}

		for ( int i = 0; i < undo.Count; i++ ) Superuser.Undo( undo[i] );
		Superuser.Reply( "Every weapon choice is forgotten: the weapon settings decide again." + (undo.Count == 0 ? " This can't be undone." : "") );
		Superuser.MenuChanged( ListName );
	}

	// The lines that put the choices back, when there are few enough for Undo
	List<string> Undoing()
	{
		var lines = new List<string>();
		if ( _choices.Count > SuperuserInvocation.MaximumUndoLines ) return lines;
		var packs = _choices.Packs();
		for ( int i = 0; i < packs.Count; i++ ) lines.Add( CommandName + " " + SuperuserSettingActions.Quote( "pack:" + packs[i] ) + " " + _choices.PackChoice( packs[i] ) );
		var weapons = _choices.Weapons();
		for ( int i = 0; i < weapons.Count; i++ ) lines.Add( CommandName + " " + SuperuserSettingActions.Quote( weapons[i] ) + " " + _choices.WeaponChoice( weapons[i] ) );
		return lines;
	}

	string Name( bool pack, string id )
	{
		if ( !pack ) return id;
		var known = _list.Pack( id );
		return "Pack " + (known is null ? CAnticheatWeaponPack.TitleOf( id ) : known.Title);
	}

	static string Words( string state )
	{
		if ( state == CAnticheatWeapons.Full ) return "full checks";
		if ( state == CAnticheatWeapons.Basic ) return "basic checks";
		if ( state == CAnticheatWeapons.Banned ) return "banned";
		return state == CAnticheatWeapons.Ignored ? "ignored" : "default";
	}

	// A list setting that names the weapon keeps deciding: say so
	static string Note( string key, CAnticheatSettings settings )
	{
		if ( settings.Weapons.Banned( key, "" ) ) return " It is banned: nobody but players exempt from CAnticheat may use it.";
		if ( settings.ExemptWeapons.Contains( key ) ) return " The Exempt weapons setting names it, so it stays ignored.";
		return settings.JudgedWeapons.Contains( key ) ? " The Weapons statistics judge setting names it, so it keeps full checks unless it is ignored." : "";
	}
}
