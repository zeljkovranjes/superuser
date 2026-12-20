/// <summary>
/// One area's own window (the menu's floating window: pin it to keep it while playing, maximise, minimise, close):
/// its switch, colour, shape editor, entry message, welcome title and exit message, each rule (<see cref="SuperuserAreasRuleBlock"/>),
/// copying another area's rules, and removal. Every change is an /area command; the window shows what the host saved,
/// and follows changes made anywhere else while it is open.
/// </summary>
public sealed class SuperuserAreasWindow : Sandbox.UI.Panel
{
	SuperuserAreaVolume _outline;
	Color _tint;
	string _seenColour = "";
	SuperuserWindow _window;
	SuperuserMenuQuery _area = new SuperuserMenuQuery();
	SuperuserMenuQuery _ranks = new SuperuserMenuQuery();
	SuperuserMenuQuery _teams = new SuperuserMenuQuery();
	SuperuserMenuQuery _mounts = new SuperuserMenuQuery();
	SuperuserMenuQuery _tools = new SuperuserMenuQuery();
	SuperuserMenuQuery _weapons = new SuperuserMenuQuery();
	SuperuserMenuQuery _areas = new SuperuserMenuQuery();
	SuperuserToggle _on;
	SuperuserColourSwatch _colour;
	Sandbox.UI.Label _facts;
	SuperuserTextField _message;
	SuperuserTextField _title;
	SuperuserTextField _subtitle;
	SuperuserTextField _exit;
	SuperuserDropdown _copy;
	List<SuperuserAreasRuleBlock> _rules = new List<SuperuserAreasRuleBlock>();
	List<string> _whoChoices = new List<string>();
	List<string> _mountChoices = new List<string>();
	List<string> _toolChoices = new List<string>();
	List<string> _weaponChoices = new List<string>();
	int _version = -1;
	string _seenTexts = "";
	string _seenMessage = "";
	string _seenTitle = "";
	string _seenExit = "";

	/// <summary>The area it shows.</summary>
	public string Area { get; private set; }

	/// <summary>Opens the window of area <paramref name="name"/> on the menu holding <paramref name="anyPanel"/> (or brings it to the front).</summary>
	public static void Open( Sandbox.UI.Panel anyPanel, string name )
	{
		var root = SuperuserMenuSections.Root( anyPanel );
		if ( root is null ) return;
		foreach ( var child in root.Children )
		{
			if ( child is not SuperuserWindow existing || !existing.HasClass( "area-window" ) || !existing.HasClass( "area-" + name ) ) continue;
			if ( existing.IsMinimised ) existing.ToggleMinimised();
			root.SetChildIndex( existing, root.ChildrenCount - 1 );
			return;
		}
		var window = new SuperuserWindow( SuperuserLocale.Text( "Area" ) + ": " + name, "superuser/windows/areas-area.json", 420, 340, 560, 600, true );
		window.AddClass( "area-window" );
		window.AddClass( "area-" + name );
		window.StyleSheet.Load( SuperuserAreasSection.StyleSheetPath );
		var panel = window.Body.AddChild( new SuperuserAreasWindow( window, name ) );
		System.Action close = panel.Close;
		window.AddClose( close );
		root.Adopt( window );
	}

	SuperuserAreasWindow( SuperuserWindow window, string name )
	{
		_window = window;
		Area = name;
		AddClass( "areas" );
		Style.FlexGrow = 1f;
		Style.MinHeight = Sandbox.UI.Length.Pixels( 0f );
		_area.List = SuperuserAreas.AreaList;
		_area.Key = name;
		Choice( _ranks, "ranks" );
		Choice( _teams, "teams" );
		Choice( _mounts, "mounts" );
		Choice( _tools, "tools" );
		Choice( _weapons, "weapons" );
		Choice( _areas, "areas" );
		// Its own column: only the wheel or typing scrolls it (see SuperuserAreasScroll)
		var scroll = AddChild( new SuperuserAreasScroll() );
		scroll.AddClass( "area-scroll" );
		BuildHead( scroll );
		BuildTexts( scroll );
		scroll.Fields.Add( _message );
		scroll.Fields.Add( _title );
		scroll.Fields.Add( _subtitle );
		scroll.Fields.Add( _exit );
		Heading( scroll, "Rules" );
		foreach ( var kind in SuperuserAreaRule.Kinds.Split( ',' ) )
		{
			var block = scroll.AddChild( new SuperuserAreasRuleBlock( this, kind ) );
			_rules.Add( block );
			if ( block.Entry is not null ) scroll.Fields.Add( block.Entry );
		}
		BuildCopy( scroll );
		System.Action remove = () =>
		{
			System.Action confirmed = Remove;
			SuperuserModal.Confirm( this, SuperuserLocale.Text( "Remove area?" ), SuperuserLocale.Format( "Remove {0} and its rules? This cannot be undone.", Area, null, null ), SuperuserLocale.Text( "Remove" ), confirmed );
		};
		window.Footer.AddChild( new SuperuserButton( SuperuserLocale.Text( "Remove area" ), "destructive", remove ) );
		System.Action top = () => { SuperuserMenuSections.Change( this, "area edit " + Area + " top", "", "" ); };
		var height = window.Footer.AddChild( new SuperuserButton( SuperuserLocale.Text( "Set height" ), "secondary", top ) );
		height.Tooltip = SuperuserLocale.Text( "Keep the floor and aim at a wall or ceiling to set the top." );
		System.Action shape = EditShape;
		var edit = window.Footer.AddChild( new SuperuserButton( SuperuserLocale.Text( "Edit shape" ), "primary", shape ) );
		edit.Tooltip = SuperuserLocale.Text( "Edit this outline on the map, preview in 3D or continue in the world." );
	}

	static void Choice( SuperuserMenuQuery query, string key )
	{
		query.List = SuperuserAreasPages.ChoiceList;
		query.Key = key;
	}

	static void Heading( Sandbox.UI.Panel parent, string text )
	{
		parent.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( text ) ) ).AddClass( "area-heading" );
	}

	void BuildHead( Sandbox.UI.Panel scroll )
	{
		var head = scroll.AddChild<Sandbox.UI.Panel>( "area-head" );
		_on = head.AddChild( new SuperuserToggle() );
		_on.Tooltip = SuperuserLocale.Text( "Off keeps the area and its rules but applies nothing." );
		System.Action<bool> flip = on => { Run( on ? "enable" : "disable", "", on ? "disable" : "enable", (on ? "Turned on " : "Turned off ") + Area ); };
		_on.Changed = flip;
		_colour = head.AddChild( new SuperuserColourSwatch() );
		System.Action pick = PickColour;
		_colour.Clicked = pick;
		System.Action<string> preview = Preview;
		System.Action<string> commit = CommitColour;
		_colour.EditHex( preview, commit );
		_facts = SuperuserText.Clip( head.AddChild( new Sandbox.UI.Label( "" ) ) );
		_facts.AddClass( "area-facts" );
	}

	void BuildTexts( Sandbox.UI.Panel scroll )
	{
		Heading( scroll, "Messages" );
		var texts = scroll.AddChild<Sandbox.UI.Panel>( "area-texts" );
		_message = Field( texts, "Entry message, in chat for everyone who walks in", SuperuserAreaVolume.MaxMessage );
		_title = Field( texts, "Welcome title (shown when the welcome title rule is on)", SuperuserAreaVolume.MaxTitle );
		_subtitle = Field( texts, "Subtitle under the title", SuperuserAreaVolume.MaxSubtitle );
		_exit = Field( texts, "Exit message (welcome title rule)", SuperuserAreaVolume.MaxMessage );
		var line = texts.AddChild<Sandbox.UI.Panel>( "area-line" );
		line.AddChild<Sandbox.UI.Panel>( "area-grow" );
		System.Action save = SaveTexts;
		line.AddChild( new SuperuserButton( SuperuserLocale.Text( "Save messages" ), "secondary", save ) );
	}

	static SuperuserTextField Field( Sandbox.UI.Panel parent, string placeholder, int most )
	{
		var field = parent.AddChild( new SuperuserTextField() );
		field.AddClass( "superuser-field" );
		field.MaxLength = most;
		field.Placeholder = SuperuserLocale.Text( placeholder );
		return field;
	}

	void BuildCopy( Sandbox.UI.Panel scroll )
	{
		Heading( scroll, "Copy rules" );
		var line = scroll.AddChild<Sandbox.UI.Panel>( "area-line" );
		SuperuserText.Clip( line.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Replace this area's rules with another area's:" ) ) ) ).AddClass( "area-rule-hint" );
		_copy = line.AddChild( new SuperuserDropdown() );
		_copy.AddClass( "area-dropdown" );
		System.Action<string> copy = from => { if ( from != "" ) SuperuserMenuSections.Change( this, "area copy " + from + " " + Area, "Copied the rules of " + from, "" ); };
		_copy.Changed = copy;
	}

	void PickColour()
	{
		if ( _seenColour == "" ) return;
		System.Action<string> preview = Preview;
		System.Action<string> commit = CommitColour;
		SuperuserColourPanel.OpenBelow( _colour, _seenColour, preview, commit );
	}

	void CommitColour( string value )
	{
		if ( _seenColour == "" || value == _seenColour ) return;
		var command = "area color " + Area + " ";
		SuperuserMenuSections.Change( this, command + value, "Changed the colour of " + Area, command + _seenColour );
	}

	void Preview( string colour )
	{
		_colour.Show( colour );
		_tint = Color.Parse( colour ) ?? Color.White;
	}

	void Run( string action, string value, string undo, string done )
	{
		var line = ("area " + action + " " + Area + " " + value).Trim();
		var back = undo == "" ? "" : "area " + undo + " " + Area;
		SuperuserMenuSections.Change( this, line, done, back );
	}

	/// <summary>A rule block's change: /area rule &lt;area&gt; &lt;kind&gt; &lt;field&gt; [value], with its Undo when it has one.</summary>
	public void Rule( string kind, string change, string undo )
	{
		var back = undo == "" ? "" : "area rule " + Area + " " + kind + " " + undo;
		SuperuserMenuSections.Change( this, "area rule " + Area + " " + kind + " " + change, SuperuserAreasText.RuleTitle( kind ) + ": " + change, back );
	}

	void SaveTexts()
	{
		var message = (_message.Text ?? "").Trim();
		var title = (_title.Text ?? "").Trim().Replace( "|", "/" );
		var subtitle = (_subtitle.Text ?? "").Trim();
		var exit = (_exit.Text ?? "").Trim();
		var heading = title + (subtitle == "" ? "" : " | " + subtitle);
		if ( message != _seenMessage ) SuperuserMenuSections.Change( this, ("area message " + Area + " " + message).Trim(), "Entry message saved", "" );
		if ( heading != _seenTitle ) SuperuserMenuSections.Change( this, ("area title " + Area + " " + heading).Trim(), "Title saved", "" );
		if ( exit != _seenExit ) SuperuserMenuSections.Change( this, ("area exit " + Area + " " + exit).Trim(), "Exit message saved", "" );
	}

	void EditShape()
	{
		SuperuserAreaDesk.Open( this, Area );
	}

	void Remove()
	{
		SuperuserMenuSections.Change( this, "area remove " + Area, "Removed " + Area, "" );
		Close();
	}

	public void Close()
	{
		if ( _window is not null && _window.IsValid() ) _window.Delete( true );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _window.IsMinimised || _window.HasClass( "passive" ) ) return;
		var scene = Game.ActiveScene;
		if ( _outline is not null && scene is not null ) SuperuserAreasEditor.Outline( scene, _outline, _tint, _outline.Ceiling );
		var data = SuperuserMenuSections.Data( this );
		if ( data.Version() == _version ) return;
		_version = data.Version();
		_whoChoices.Clear();
		Ids( data.Page( _ranks ), _whoChoices );
		Ids( data.Page( _teams ), _whoChoices );
		_mountChoices.Clear();
		Ids( data.Page( _mounts ), _mountChoices );
		_toolChoices.Clear();
		_weaponChoices.Clear();
		_toolChoices.AddRange( _mountChoices );
		_weaponChoices.AddRange( _mountChoices );
		Ids( data.Page( _tools ), _toolChoices );
		Ids( data.Page( _weapons ), _weaponChoices );
		Names( data.Page( _areas ) );
		var page = data.Page( _area );
		if ( page is null || page.State == "pending" ) return;
		var item = page.Items.Count > 0 ? page.Items[0] as JsonObject : null;
		if ( item is null )
		{
			_outline = null;
			_facts.Text = SuperuserLocale.Text( "This area is gone." );
			return;
		}
		Show( item );
	}

	/// <summary>The ids of an areas.choices page (items of grouped "ids"), added to <paramref name="into"/>.</summary>
	public static void Ids( SuperuserMenuPage page, List<string> into )
	{
		for ( int i = 0; page is not null && i < page.Items.Count; i++ )
		{
			var item = page.Items[i] as JsonObject;
			var ids = item is null ? null : item["ids"] as JsonArray;
			for ( int j = 0; ids is not null && j < ids.Count && j < SuperuserAreasPages.ChoicesPerItem; j++ )
			{
				var id = ids[j] is null ? "" : ids[j].GetValue<string>();
				if ( id != "" ) into.Add( id );
			}
		}
	}

	void Names( SuperuserMenuPage page )
	{
		_copy.ClearChoices();
		_copy.Add( "", SuperuserLocale.Text( "Pick an area..." ) );
		var names = new List<string>();
		Ids( page, names );
		foreach ( var name in names )
			if ( name != Area ) _copy.Add( name, name );
		_copy.Set( "", false );
	}

	void Show( JsonObject item )
	{
		var on = item["enabled"] is null || item["enabled"].GetValue<bool>();
		_on.Set( on, false );
		_seenColour = SuperuserMenuHostRows.Text( item, "colour" );
		Preview( _seenColour );
		_outline = SuperuserAreaVolume.Read( item );
		if ( _outline.Count == 0 ) _outline = _outline.Editable();
		_facts.Text = Facts( item );
		var texts = Words( item, "message" ) + "\n" + Words( item, "title" ) + "\n" + Words( item, "subtitle" ) + "\n" + Words( item, "exit" );
		if ( texts != _seenTexts )
		{
			_seenTexts = texts;
			_seenMessage = Words( item, "message" );
			_seenTitle = Words( item, "title" ) + (Words( item, "subtitle" ) == "" ? "" : " | " + Words( item, "subtitle" ));
			_seenExit = Words( item, "exit" );
			_message.Text = Words( item, "message" );
			_title.Text = Words( item, "title" );
			_subtitle.Text = Words( item, "subtitle" );
			_exit.Text = Words( item, "exit" );
		}
		var rules = item["rules"] as JsonObject;
		var kinds = SuperuserAreaRule.Kinds.Split( ',' );
		for ( int i = 0; i < _rules.Count && i < kinds.Length; i++ )
		{
			var choices = kinds[i] == "tools" ? _toolChoices : kinds[i] == "weapons" ? _weaponChoices : _mountChoices;
			_rules[i].Take( rules is null ? null : rules[kinds[i]] as JsonObject, _whoChoices, choices );
		}
	}

	static string Words( JsonObject item, string name ) => SuperuserMenuHostRows.Text( item, name );

	static string Facts( JsonObject item )
	{
		var box = item["box"] is not null && item["box"].GetValue<bool>();
		var points = item["points"] as JsonArray;
		var count = box ? 4 : points is null ? 0 : points.Count / 2;
		var local = item["local"] is null || item["local"].GetValue<bool>();
		var editing = item["editing"] is not null && item["editing"].GetValue<bool>();
		var low = item["minz"] is null ? 0.0 : item["minz"].GetValue<double>();
		var high = item["maxz"] is null ? 0.0 : item["maxz"].GetValue<double>();
		var where = local ? SuperuserLocale.Text( "this map" ) : SuperuserLocale.Text( "every map" );
		return count + " " + SuperuserLocale.Text( "points" ) + ", " + (int)Math.Round( high - low ) + " " + SuperuserLocale.Text( "units high" ) + ", " + where
			+ (editing ? ", " + SuperuserLocale.Text( "being drawn" ) : "");
	}
}
