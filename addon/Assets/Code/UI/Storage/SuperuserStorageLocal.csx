/// <summary>
/// The Storage page's "This server" card: the local database (its kind, records, size and how often it saves), the
/// outcome of the last status, flush or convert request, its one action (Save now, or Convert for legacy files) and
/// a quiet footnote on what a crash can lose.
/// </summary>
public sealed class SuperuserStorageLocal
{
	Sandbox.UI.Panel _card;
	Sandbox.UI.Label _about;
	Sandbox.UI.Panel _file;
	Sandbox.UI.Panel _records;
	Sandbox.UI.Panel _size;
	Sandbox.UI.Panel _saves;
	Sandbox.UI.Panel _line;
	Sandbox.UI.Panel _buttons;
	SuperuserButton _action;
	Sandbox.UI.Label _foot;
	string _mode = "";
	bool _remote;

	/// <summary>The card, for the page to mark it in use.</summary>
	public Sandbox.UI.Panel Card => _card;

	public void Build( Sandbox.UI.Panel parent, System.Action act )
	{
		_card = SuperuserStorageParts.Card( parent, "save", "This server" );
		SuperuserStorageParts.InUse( _card, true );
		_about = SuperuserStorageParts.Text( _card, "", "storage-card-about" );
		var facts = _card.AddChild<Sandbox.UI.Panel>( "storage-facts" );
		_file = SuperuserStorageParts.Fact( facts, "Kept in" );
		_records = SuperuserStorageParts.Fact( facts, "Records" );
		_size = SuperuserStorageParts.Fact( facts, "Size" );
		_saves = SuperuserStorageParts.Fact( facts, "Saves" );
		_line = SuperuserStorageParts.Line( _card, "storage-card-state" );
		_buttons = _card.AddChild<Sandbox.UI.Panel>( "storage-buttons" );
		_action = _buttons.AddChild( new SuperuserButton( "", "secondary", act ) );
		_foot = SuperuserStorageParts.Text( _card, "", "storage-foot" );
		Show( "", "", "", false );
	}

	/// <summary>Shows storage <paramref name="mode"/> and the last request's <paramref name="message"/> in <paramref name="tone"/>.</summary>
	public void Show( string mode, string message, string tone, bool busy )
	{
		_mode = mode;
		_about.Text = SuperuserLocale.Text( About( mode ) );
		SuperuserStorageParts.Value( _file, SuperuserLocale.Text( Kind( mode ) ) );
		SuperuserStorageParts.State( _line, message, tone );
		var sharded = mode == "sharded";
		_buttons.SetClass( "hidden", !sharded && mode != "legacy" );
		_action.Text = SuperuserLocale.Text( sharded ? "Save now" : "Convert" );
		_action.SetEnabled( !busy, message );
		if ( !busy ) _action.Tooltip = sharded ? "/storage flush" : "/storage convert";
		if ( !sharded )
		{
			SuperuserStorageParts.Value( _records, "" );
			SuperuserStorageParts.Value( _size, "" );
		}
		Saves();
	}

	/// <summary>The local database's mirrored records and their size, from the remote storage status.</summary>
	/// <param name="sending">Whether changes go to a remote database in use (the footnote says how fast).</param>
	public void Counts( long records, long bytes, bool sending )
	{
		_remote = sending;
		var known = _mode == "sharded" && records > 0;
		SuperuserStorageParts.Value( _records, known ? records.ToString( "N0" ) : "" );
		SuperuserStorageParts.Value( _size, known ? SuperuserLogsTime.Size( bytes ) : "" );
		Saves();
	}

	void Saves()
	{
		var sharded = _mode == "sharded";
		var saves = sharded ? "Every 45 seconds" : _mode == "legacy" ? "Each change, at once" : "";
		SuperuserStorageParts.Value( _saves, SuperuserLocale.Text( saves ) );
		var foot = "";
		if ( sharded && _remote ) foot = "Staff actions reach the remote database within seconds, other changes every 45 seconds. A crash can lose up to 45 seconds of changes.";
		else if ( sharded ) foot = "A crash can lose up to 45 seconds of changes. A clean shutdown saves everything.";
		else if ( _mode == "legacy" ) foot = "Convert to keep everything in one database file. Remote storage needs it.";
		_foot.Text = SuperuserLocale.Text( foot );
		_foot.SetClass( "hidden", foot == "" );
	}

	static string About( string mode )
	{
		switch ( mode )
		{
			case "sharded": return "The database file on this server's disk.";
			case "legacy": return "Separate files on this server's disk.";
			case "converting": return "Copying the files into one database...";
			case "custom": return "A custom provider manages this server's data.";
			case "session": return "Kept in memory. Nothing is written to this host's disk.";
		}
		return "Checking...";
	}

	static string Kind( string mode )
	{
		switch ( mode )
		{
			case "sharded": return "superuser/store.db";
			case "legacy": return "Legacy files";
			case "converting": return "Moving to store.db";
			case "custom": return "Custom provider";
			case "session": return "Memory, this session";
		}
		return "";
	}
}
