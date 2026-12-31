/// <summary>One module's authorized reader settings. The order is independent of the document slots, so moving a page never rewrites its content.</summary>
public sealed class SBReaderEditorDraft
{
	public Dictionary<string, SuperuserMenuSetting> Fields = new Dictionary<string, SuperuserMenuSetting>();
	public Dictionary<string, string> Changes = new Dictionary<string, string>();
	public string StyleKey, RevisionKey, AliasKey;
	public string StyleProblem = "";
	public SBReaderStyle Design;
	public int Selected;
	public int Count;
	public string Order;
	Dictionary<string, string> _checked = new Dictionary<string, string>();
	Dictionary<string, string> _issues = new Dictionary<string, string>();
	string _original;
	string _prefix;
	List<SBReaderEditorStep> _steps = new List<SBReaderEditorStep>();
	int _cursor = -1;
	public bool CanUndo => _cursor > 0;
	public bool CanRedo => _cursor + 1 < _steps.Count;

	public SBReaderEditorDraft( SBViewWire node, List<SuperuserMenuSetting> settings )
	{
		_prefix = node.Module + ".";
		StyleKey = node.Arg( "style", 0, "" );
		RevisionKey = node.Arg( "revision", 4, "" );
		var groups = node.Arg( "pages", 1, "" ).Split( ',' );
		var display = node.Arg( "display", 2, "" );
		var behavior = node.Arg( "behavior", 3, "" );
		if ( groups.Length < 2 || groups.Length > SBPageBundle.MaximumTabs ) throw new Exception( "Declare two to five reader page groups." );
		foreach ( var item in settings )
		{
			if ( item.Module != node.Module || !item.Key.StartsWith( _prefix ) ) continue;
			var name = item.Key.Substring( _prefix.Length );
			Fields[name] = item;
			if ( item.Group == behavior && name.StartsWith( "alias_" ) && AliasKey is null ) AliasKey = name;
		}
		Require( StyleKey, "text", "", true );
		Require( "mode", "choice", "", false );
		Require( "tabs", "integer", "", false );
		Require( "reader_order", "text", "", false );
		Require( "title", "text", display, false );
		Require( "delay", "integer", display, false );
		Require( "show_on_join", "bool", behavior, false );
		Require( "frequency", "choice", behavior, false );
		Require( RevisionKey, "integer", behavior, false );
		if ( AliasKey is not null ) Require( AliasKey, "text", behavior, false );
		for ( int i = 0; i < groups.Length; i++ )
		{
			var slot = i == 0 ? "" : (i + 1).ToString();
			var group = groups[i].Trim();
			Require( "label" + slot, "text", group, false );
			Require( "body" + slot, "text", group, true );
			Require( "url" + slot, "text", group, false );
			Require( "source" + slot, "choice", group, false );
			Require( "format" + slot, "choice", group, false );
			// Reader modules made before Superuser 0.1.39 don't have it
			if ( Fields.ContainsKey( "website" + slot ) ) Require( "website" + slot, "text", group, false );
		}
		var natural = "12345".Substring( 0, groups.Length );
		Order = Get( "reader_order" );
		if ( Order.Length != groups.Length ) Order = natural;
		foreach ( var id in natural ) if ( !Order.Contains( id ) ) Order = natural;
		Count = Get( "mode" ) == "Tabbed" ? Math.Clamp( Number( "tabs" ), 2, groups.Length ) : 1;
		try { Design = SBReaderStyle.Read( Get( StyleKey ) ); _original = Design.Encode(); }
		catch ( Exception )
		{
			Design = new SBReaderStyle();
			StyleProblem = "Saved layout is invalid. Choose a preset or import a layout to replace it.";
		}
	}

	// Checkpoint after all changes in one interaction, not each individual setting written by a page operation.
	public void Remember( bool style, bool join )
	{
		var previous = _cursor < 0 ? null : _steps[_cursor];
		if ( previous is not null && previous.Matches( this ) && !(style && StyleProblem != "") )
		{
			previous.Selected = Selected;
			return;
		}
		while ( _steps.Count > _cursor + 1 ) _steps.RemoveAt( _steps.Count - 1 );
		var step = new SBReaderEditorStep( this, style || previous is null ? null : previous.Design );
		if ( join && _cursor > 0 ) { _steps[_cursor] = step; return; }
		_steps.Add( step );
		if ( _steps.Count > SuperuserCodeHistory.MostSteps + 1 ) _steps.RemoveAt( 0 );
		_cursor = _steps.Count - 1;
	}

	public bool Step( bool redo )
	{
		var next = _cursor + (redo ? 1 : -1);
		if ( next < 0 || next >= _steps.Count ) return false;
		_cursor = next;
		_steps[next].Restore( this );
		return true;
	}

	void Require( string name, string kind, string group, bool document )
	{
		if ( !Fields.ContainsKey( name ) ) throw new Exception( "Reader settings unavailable. Check edit access to " + _prefix + name + "." );
		var item = Fields[name];
		if ( item.Kind != kind || item.Document != document || group != "" && item.Group != group )
			throw new Exception( "Check the reader setting type and group for " + item.Key + "." );
	}

	public string Get( string name ) => Changes.ContainsKey( name ) ? Changes[name] : Fields[name].Value;
	public int Number( string name ) => (int)SuperuserArgumentParser.ReadInteger( Get( name ) );
	public void Set( string name, string value )
	{
		if ( value == Fields[name].Value ) Changes.Remove( name );
		else Changes[name] = value;
	}

	public void UpdateStyle()
	{
		try
		{
			var encoded = Design.Encode();
			Set( StyleKey, encoded == _original ? Fields[StyleKey].Value : encoded );
			StyleProblem = "";
		}
		catch ( Exception e ) { StyleProblem = e.Message; }
	}

	public void Saved( string name, string value )
	{
		var item = Fields[name];
		// A save changes the baseline. Undo still edits only the draft, never the server or its notification counter.
		if ( name != RevisionKey )
		{
			foreach ( var step in _steps )
			{
				if ( !step.Changes.ContainsKey( name ) ) step.Changes[name] = item.Value;
				else if ( step.Changes[name] == value ) step.Changes.Remove( name );
			}
		}
		// Never mutate the shared menu snapshot while waiting for its replacement.
		Fields[name] = new SuperuserMenuSetting { Key = item.Key, Kind = item.Kind, Document = item.Document, Value = value, Max = item.Max };
		if ( Changes.ContainsKey( name ) && Changes[name] == value ) Changes.Remove( name );
		if ( name == StyleKey ) _original = value;
	}

	public string Slot( int index ) => Order[index] == '1' ? "" : Order.Substring( index, 1 );
	public string PageName( int index )
	{
		var label = SBChatText.Clean( Get( "label" + Slot( index ) ), 28 ).Trim();
		return label == "" ? "Page " + (index + 1) : label;
	}
	public bool External( int index ) => Get( Count == 1 ? "mode" : "source" + Slot( index ) ) == "Website";
	public string Url => External( Selected ) ? Get( "url" + Slot( Selected ) ).Trim() : "";
	public bool HasWebsite( int index ) => Fields.ContainsKey( "website" + Slot( index ) );
	public string Website( int index ) => HasWebsite( index ) ? Get( "website" + Slot( index ) ).Trim() : "";

	public void Source( string source )
	{
		var web = source == "website";
		var slot = Slot( Selected );
		Set( Count == 1 ? "mode" : "source" + slot, web ? "Website" : "Local" );
		if ( !web ) Set( "format" + slot, source );
	}

	public void Move( int from, int to )
	{
		var id = Order.Substring( from, 1 );
		var rest = Order.Substring( 0, from ) + Order.Substring( from + 1 );
		Order = rest.Substring( 0, to ) + id + rest.Substring( to );
		Set( "reader_order", Order );
		Selected = to;
	}

	public void Add( bool duplicate )
	{
		if ( Count == 1 ) Set( "source" + Slot( 0 ), Get( "mode" ) );
		var from = Slot( Selected );
		var to = Slot( Count );
		if ( duplicate )
		{
			Set( "label" + to, SBChatText.Clean( PageName( Selected ), 21 ) + " (copy)" );
			Set( "body" + to, Get( "body" + from ) );
			Set( "source" + to, Get( "source" + from ) );
			Set( "format" + to, Get( "format" + from ) );
			Set( "url" + to, Get( "url" + from ) );
			if ( HasWebsite( Selected ) && HasWebsite( Count ) ) Set( "website" + to, Get( "website" + from ) );
		}
		Selected = Count;
		Count++;
		Set( "tabs", Count.ToString() );
		Set( "mode", "Tabbed" );
	}

	public void Remove()
	{
		var next = Math.Min( Selected, Count - 2 );
		var slot = Slot( Selected );
		foreach ( var name in new string[] { "label", "body", "source", "format", "url", "website" } ) Changes.Remove( name + slot );
		Move( Selected, Count - 1 );
		Selected = next;
		Count--;
		if ( Count == 1 ) Set( "mode", Get( "source" + Slot( 0 ) ) );
		else Set( "tabs", Count.ToString() );
	}

	// Reuse the delivery limits and blank-page fallback, without granting any domain or issuing a request.
	public SBPageBundle Sample()
	{
		var sample = new SBPageBundle();
		sample.Start( Get( "title" ), Number( "delay" ), "" );
		for ( int i = 0; i < Count; i++ )
		{
			var slot = Slot( i );
			if ( Count > 1 ) sample.Tab( Get( "label" + slot ) );
			sample.Add( null, Get( "body" + slot ), Get( "format" + slot ) );
		}
		return sample;
	}

	public string Problem()
	{
		if ( StyleProblem != "" ) return StyleProblem;
		for ( int i = 0; i < Count; i++ )
		{
			var slot = Slot( i );
			if ( External( i ) && SBWebPolicy.DocumentHost( Get( "url" + slot ).Trim() ) == "" )
				return "Page " + (i + 1) + ": enter a public HTTPS address for the HTML page, without ? or #.";
			var site = Website( i );
			if ( site != "" && SBWebPolicy.Host( site ) == "" ) return "Page " + (i + 1) + ": enter a public HTTPS website URL, or leave it empty.";
			var body = Get( "body" + slot );
			if ( body.Contains( '\t' ) ) return "Page " + (i + 1) + ": replace tabs with spaces.";
			if ( Get( "format" + slot ) == "html" && !string.IsNullOrWhiteSpace( body ) )
			{
				if ( !_checked.ContainsKey( slot ) || _checked[slot] != body )
				{
					_checked[slot] = body;
					_issues[slot] = SBReaderMarkup.Problem( body );
				}
				if ( _issues[slot] != "" ) return "Page " + (i + 1) + ": " + _issues[slot];
			}
		}
		if ( AliasKey is not null )
		{
			var alias = Get( AliasKey ).Trim();
			if ( alias != "" && (alias.Length > 24 || !SBParser.IsId( alias ) || alias.Contains( "-" )) )
				return "Alias: start with a letter. Use up to 24 lowercase letters, digits or underscores.";
		}
		return "";
	}
}
