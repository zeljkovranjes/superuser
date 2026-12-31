/// <summary>One detached row, edited through two tabs. Presets operate on the same ordered parts as the cards.</summary>
public sealed class SBRecordInspector : Sandbox.UI.Panel
{
	JsonObject _draft;
	JsonArray _parts;
	Sandbox.UI.Panel _header;
	Sandbox.UI.Panel _body;
	Sandbox.UI.Panel _settings;
	Sandbox.UI.Panel _cards;
	Sandbox.UI.Panel _reveal;
	Sandbox.UI.Label _caption;
	Sandbox.UI.Label _title;
	SuperuserSegmented _tabs;
	SuperuserButton _add;
	SuperuserButton _save;
	SuperuserButton _reload;
	Sandbox.UI.Panel _footer;
	SuperuserStatusMark _empty;
	SuperuserTextField _name;
	SuperuserTextField _priority;
	Dictionary<string, SuperuserButton> _quick = new Dictionary<string, SuperuserButton>();
	public SBRecordCollection Owner { get; private set; }
	public string AddLabel { get; private set; }

	public SBRecordInspector( SBRecordCollection owner, JsonObject draft, bool settings )
	{
		Owner = owner;
		_draft = draft;
		var schema = owner.Schema;
		var title = schema.Parts;
		if ( title.Length > 1 && title.EndsWith( "s" ) ) title = title.Substring( 0, title.Length - 1 );
		AddLabel = SuperuserLocale.Text( "Add" ) + " " + title;
		AddClass( "sb-stack record-inspector" );
		_header = AddChild<Sandbox.UI.Panel>( "record-toolbar" );
		System.Action cancel = owner.Cancel;
		_header.AddChild( new SuperuserIconButton( "arrow-left", SuperuserLocale.Text( "Back to list" ), "", cancel ) );
		var color = _header.AddChild<Sandbox.UI.Panel>( "record-color" );
		color.Style.BackgroundColor = SuperuserColours.Parse( draft["color"].GetValue<string>() ) ?? Color.White;
		_title = SuperuserText.Clip( _header.AddChild( new Sandbox.UI.Label( draft["name"].GetValue<string>(), "record-heading" ) ) );
		_title.Tokenize = false;
		System.Action reload = () =>
		{
			owner.Dialog( SuperuserModal.Confirm( this, SuperuserLocale.Text( "Reload?" ), SuperuserLocale.Text( "Discard these edits and load the latest list?" ), SuperuserLocale.Text( "Reload" ), cancel ) );
		};
		_reload = _header.AddChild( new SuperuserButton( SuperuserLocale.Text( "Reload" ), "secondary hidden", reload ) );
		_tabs = AddChild<Sandbox.UI.Panel>( "ui-nav" ).AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_caption = _tabs.Add( "parts", schema.Parts, "", "" ).GetChild( 0, false ) as Sandbox.UI.Label;
		_tabs.Add( "settings", SuperuserLocale.Text( "Settings" ), "", "" );
		_body = AddChild<Sandbox.UI.Panel>( "sb-stack ui-scroll-column" );
		_body.CanDragScroll = false;
		if ( schema.Templates ) Presets();
		_empty = SuperuserEmptyState.Add( _body, SuperuserLocale.Text( "No" ) + " " + schema.Parts.ToLowerInvariant() + " " + SuperuserLocale.Text( "added yet." ) );
		_cards = _body.AddChild<Sandbox.UI.Panel>( "sb-stack" );
		System.Action pick = () => { SBRecordPicker.Open( this ); };
		_add = _body.AddChild( new SuperuserButton( AddLabel, "secondary", pick ) );
		_add.LeadingIcon( "add" );
		LoadParts();
		_settings = AddChild<Sandbox.UI.Panel>( "sb-stack record-settings ui-scroll-column" );
		_footer = AddChild<Sandbox.UI.Panel>( "ui-footer" );
		Settings( color );
		_footer.AddChild( new SuperuserButton( SuperuserLocale.Text( "Cancel" ), "secondary", cancel ) );
		System.Action save = Save;
		_save = _footer.AddChild( new SuperuserButton( SuperuserLocale.Text( "Save" ), "primary", save ) );
		System.Action<string> change = tab => { _settings.SetClass( "hidden", tab != "settings" ); _body.SetClass( "hidden", tab == "settings" ); };
		_tabs.Changed = change;
		_tabs.Set( settings ? "settings" : "parts", true );
		_reveal = _header;
	}

	void Presets()
	{
		Sandbox.UI.Panel chips = null;
		foreach ( var variant in Owner.Schema.Variants )
		{
			if ( !variant.Quick ) continue;
			if ( chips is null )
			{
				SuperuserSectionHeader.Add( _body, SuperuserLocale.Text( "Quick presets" ) );
				chips = _body.AddChild<Sandbox.UI.Panel>( "record-presets" );
			}
			System.Action apply = () =>
			{
				var card = FindPart( variant );
				if ( card is null ) Append( variant );
				else card.Flip();
			};
			var chip = SuperuserFilterChip.Add( chips, variant.Title, variant.Description, apply );
			chip.LeadingIcon( SBRecordPart.Icon( variant ) );
			_quick[variant.Id] = chip;
		}
	}

	public void RefreshQuick( SBRecordVariant variant, bool on )
	{
		if ( _quick.ContainsKey( variant.Id ) ) SuperuserFilterChip.SetActive( _quick[variant.Id], on );
	}

	void LoadParts()
	{
		_parts = _draft["parts"] as JsonArray;
		_cards.DeleteChildren( true );
		for ( int i = 0; i < _parts.Count; i++ ) _cards.AddChild( new SBRecordPart( this, _parts[i] as JsonObject ) );
		Reindex();
	}

	SBRecordPart Card( int index ) => _cards.GetChild( index, false ) as SBRecordPart;

	public SBRecordPart FindPart( SBRecordVariant variant )
	{
		for ( int i = 0; i < _parts.Count; i++ ) if ( Card( i ).Variant == variant ) return Card( i );
		return null;
	}

	void Reindex()
	{
		_caption.Text = Owner.Schema.Parts + " (" + _parts.Count + ")";
		_empty.SetClass( "hidden", _parts.Count != 0 );
		_cards.SetClass( "hidden", _parts.Count == 0 );
		_add.Parent = _parts.Count == 0 ? _empty : _body;
		_add.SetClass( "ui-empty-action", _parts.Count == 0 );
		_add.SetEnabled( _parts.Count < 48 && Owner.Schema.Variants.Count > 0, SuperuserLocale.Text( "No more items available." ) );
		for ( int i = 0; i < _parts.Count; i++ ) Card( i ).PositionInList( i, _parts.Count );
		foreach ( var id in _quick.Keys )
		{
			var variant = Owner.Schema.Variant( id );
			var card = FindPart( variant );
			var chip = _quick[id];
			chip.SetEnabled( _parts.Count < 48 || card is not null, SuperuserLocale.Text( "No more items available." ) );
			if ( _parts.Count < 48 || card is not null ) chip.Tooltip = variant.Description;
			RefreshQuick( variant, card is not null && card.Part["enabled"].GetValue<bool>() );
		}
	}

	public void Append( SBRecordVariant variant )
	{
		if ( _parts.Count >= 48 || !variant.Repeatable && FindPart( variant ) is not null ) return;
		var part = variant.Create();
		_parts.Add( part );
		var card = _cards.AddChild( new SBRecordPart( this, part ) );
		card.Expand( true );
		Reindex();
		_reveal = card;
	}

	public void Move( SBRecordPart card, int step )
	{
		var index = card.SiblingIndex;
		var next = index + step;
		if ( next < 0 || next >= _parts.Count ) return;
		_parts.RemoveAt( index );
		_parts.Insert( next, card.Part );
		_cards.SetChildIndex( card, next );
		Reindex();
		_reveal = card;
	}

	public void RemovePart( SBRecordPart card )
	{
		_parts.RemoveAt( card.SiblingIndex );
		card.Delete( true );
		Reindex();
	}

	Sandbox.UI.Panel Property( string label )
	{
		var line = _settings.AddChild<Sandbox.UI.Panel>( "record-property" );
		line.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( label ), "record-key" ) );
		return line;
	}

	void Settings( Sandbox.UI.Panel color )
	{
		_name = SuperuserSearchInput.Plain( Property( "Name" ), Owner.Schema.Singular, "", 64 );
		_name.Text = _draft["name"].GetValue<string>();
		System.Action<string> choose = hex =>
		{
			_draft["color"] = JsonValue.Create( hex );
			color.Style.BackgroundColor = SuperuserColours.Parse( hex ) ?? Color.White;
		};
		SBRecordFieldEditor.ColorField( Property( "Color" ), _draft["color"].GetValue<string>(), choose );
		_priority = SuperuserSearchInput.Plain( Property( "Priority" ), "0", SuperuserLocale.Text( "Higher values take precedence." ), 8 );
		_priority.Text = _draft["priority"].GetValue<int>().ToString();
		if ( Owner.Schema.Spatial )
		{
			var bounds = Property( "Bounds" ).AddChild<Sandbox.UI.Panel>( "record-line" );
			SuperuserStatusBadge.Add( bounds, SBRecordCollection.Shape( _draft ), "muted" );
			System.Action map = () => { if ( ReadSettings() ) Owner.Bounds( _draft, false ); };
			System.Action world = () => { if ( ReadSettings() ) Owner.Bounds( _draft, true ); };
			bounds.AddChild( new SuperuserButton( SuperuserLocale.Text( "Edit on Map" ), "secondary", map ) );
			bounds.AddChild( new SuperuserButton( SuperuserLocale.Text( "Edit In-World" ), "secondary", world ) );
		}
		var id = _draft["id"].GetValue<string>();
		var rows = Owner.Rows;
		if ( rows.Count > (id == "" ? 0 : 1) )
		{
			var from = Property( "Copy settings from" ).AddChild( new SuperuserDropdown() );
			from.Add( "", SuperuserLocale.Text( "Choose..." ) );
			for ( int i = 0; i < rows.Count; i++ )
			{
				var key = rows[i]["id"].GetValue<string>();
				if ( key != id ) from.Add( key, rows[i]["name"].GetValue<string>() );
			}
			from.Set( "", false );
			System.Action<string> copy = key =>
			{
				from.Set( "", false );
				for ( int i = 0; i < rows.Count; i++ )
					if ( rows[i]["id"].GetValue<string>() == key ) { CopyFrom( rows[i] as JsonObject ); break; }
			};
			from.Changed = copy;
		}
		if ( id == "" ) return;
		System.Action duplicate = () =>
		{
			if ( !ReadSettings() ) return;
			_draft["id"] = JsonValue.Create( "" );
			var name = _draft["name"].GetValue<string>();
			var suffix = " (" + SuperuserLocale.Text( "Copy" ) + ")";
			if ( name.Length + suffix.Length > 64 ) name = name.Substring( 0, 64 - suffix.Length );
			_draft["name"] = JsonValue.Create( name + suffix );
			Owner.Edit( _draft, true );
		};
		_footer.AddChild( new SuperuserButton( SuperuserLocale.Text( "Duplicate" ), "secondary footer-start", duplicate ) ).SetEnabled( rows.Count < SBRecordBook.MaxRows, SuperuserLocale.Text( "Collection is full." ) );
	}

	void CopyFrom( JsonObject row )
	{
		System.Action copy = () =>
		{
			_draft["parts"] = row["parts"].DeepClone();
			LoadParts();
			_tabs.Set( "parts", true );
		};
		Owner.Dialog( SuperuserModal.Confirm( this, SuperuserLocale.Text( "Replace" ) + " " + Owner.Schema.Parts + "?",
			SuperuserLocale.Text( "Copy from" ) + " " + row["name"].GetValue<string>() + "?", SuperuserLocale.Text( "Replace" ), copy ) );
	}

	bool ReadSettings()
	{
		for ( int i = 0; i < _parts.Count; i++ ) Card( i ).Flush();
		var title = _name.Text.Trim();
		var priority = _priority.Text.Trim();
		var number = SuperuserArgumentParser.IsInteger( priority ) ? SuperuserArgumentParser.ReadInteger( priority ) : 1000001;
		if ( !SBRecordSchema.ShortText( title ) || number < -1000000 || number > 1000000 )
		{
			_tabs.Set( "settings", true );
			var invalid = !SBRecordSchema.ShortText( title );
			Owner.Notice( SuperuserLocale.Text( invalid ? "Enter a name." : "Priority must be an integer between -1000000 and 1000000." ), true );
			if ( invalid ) _name.Focus(); else _priority.Focus();
			_reveal = _header;
			return false;
		}
		_draft["name"] = JsonValue.Create( title );
		_draft["priority"] = JsonValue.Create( (int)number );
		return true;
	}

	void Save()
	{
		if ( !ReadSettings() ) return;
		for ( int i = 0; i < _parts.Count; i++ )
		{
			var card = Card( i );
			try { card.Variant.Validate( card.Part ); card.Problem( "" ); }
			catch ( Exception error )
			{
				_tabs.Set( "parts", true );
				card.Expand( true );
				card.Problem( error.Message );
				Owner.Notice( card.Variant.Title + ": " + error.Message, true );
				_reveal = card;
				return;
			}
		}
		Owner.Save( _draft );
	}

	public void Stale()
	{
		_reload.RemoveClass( "hidden" );
		_save.SetEnabled( false, SuperuserLocale.Text( "Reload before saving." ) );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _title.Text != _name.Text ) _title.Text = _name.Text;
		if ( _reveal is null || !_reveal.IsValid() || _reveal.Box.Rect.Height <= 0f ) return;
		Owner.Reveal( _reveal );
		_reveal = null;
	}
}
