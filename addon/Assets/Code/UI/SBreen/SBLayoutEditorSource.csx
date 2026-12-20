/// <summary>One code surface per inspector. HTML/CSS share the draft and the same parser as published layouts.</summary>
public sealed class SBLayoutEditorSource : Sandbox.UI.Panel
{
	SBLayoutEditor _owner;
	SBScoreboardLayout _draft;
	SuperuserDropdown _insert;
	SuperuserCodeEditor _code;
	SuperuserModal _dialog;
	string _language = "";
	string _displayed = "";
	bool _visual;
	int _htmlCaret, _cssCaret;

	public SBLayoutEditorSource( SBLayoutEditor owner )
	{
		_owner = owner;
		AddClass( "layout-source" );
		var bar = AddChild<Sandbox.UI.Panel>( "layout-tools" );
		_insert = bar.AddChild( new SuperuserDropdown() );
		System.Action<string> insert = Insert;
		_insert.Changed = insert;
		System.Action reset = ClearTemplate;
		bar.AddChild( new SuperuserIconButton( "reset", SuperuserLocale.Text( "Remove HTML and CSS" ), "", reset ) );
		_code = AddChild( new SuperuserCodeEditor( SBMarkup.MaxHtml ) );
		_code.SetComments( false );
		System.Func<string, SuperuserCodeProblem> check = CheckSource;
		System.Func<string, int[]> color = Highlight;
		_code.Check = check;
		_code.Highlight = color;
	}

	public void ReadDraft( SBScoreboardLayout draft )
	{
		_draft = draft;
		_language = "";
		_visual = draft.Html == "" && draft.Css == "";
		UpdateReset();
		_htmlCaret = 0;
		_cssCaret = 0;
	}

	public void SelectSource( string language )
	{
		if ( language == _language && (!_visual || _displayed == _draft.Source( language == "HTML" )) ) { _code.Code.FocusEditor(); return; }
		if ( _language == "HTML" ) _htmlCaret = _code.Code.CaretAt;
		if ( _language == "CSS" ) _cssCaret = _code.Code.CaretAt;
		_language = language;
		var html = language == "HTML";
		_insert.ClearChoices();
		_insert.Add( "", SuperuserLocale.Text( html ? "Insert template or binding" : "Insert style rule" ) );
		if ( html )
		{
			_insert.Add( SBScoreboardLayout.VisualHtml, SuperuserLocale.Text( "Layout using visual columns" ) );
			var schema = SBScoreboardLayout.Schema();
			Bindings( "Layout slots", schema.Names( false, true ), true );
			Bindings( "Layout text", schema.Names( false, false ), false );
			Bindings( "Player slots", schema.Names( true, true ), true );
			Bindings( "Player text", schema.Names( true, false ), false );
		}
		else
		{
			_insert.Add( "main {\n  gap: 8px;\n  padding: 12px;\n}\n", SuperuserLocale.Text( "Main spacing" ) );
			_insert.Add( "div {\n  align-items: center;\n  gap: 8px;\n  border-radius: 6px;\n  background-color: #22242a;\n}\n", SuperuserLocale.Text( "Row surface" ) );
			_insert.Add( "span {\n  font-size: 14px;\n  font-weight: 600;\n  color: #79d9cc;\n}\n", SuperuserLocale.Text( "Span typography" ) );
			_insert.Add( "main {\n  background: linear-gradient(to right, #22242a, #191a1e);\n}\n", SuperuserLocale.Text( "Main gradient" ) );
		}
		_insert.Set( "", false );
		_code.Code.MostLength = html ? SBMarkup.MaxHtml : SBMarkup.MaxCss;
		LoadSource( html );
		_code.Code.PutCaret( html ? _htmlCaret : _cssCaret );
	}

	void LoadSource( bool html )
	{
		_displayed = _visual ? _draft.Source( html ) : html ? _draft.Html : _draft.Css;
		_code.Load( _displayed );
	}

	void Bindings( string title, string names, bool slot )
	{
		_insert.AddGroup( SuperuserLocale.Text( title ) );
		foreach ( var name in names.Split( ',' ) )
		{
			var text = slot ? "<slot name=\"" + name + "\"/>" : "{{" + name + "}}";
			_insert.Add( text, text );
		}
	}

	void Insert( string snippet )
	{
		if ( snippet == "" ) return;
		_insert.Set( "", false );
		var entry = _code.Code;
		var whole = snippet == SBScoreboardLayout.VisualHtml;
		if ( !entry.ReplaceRange( whole ? 0 : entry.SelectionFrom, whole ? _code.Text.Length : entry.SelectionTo, snippet ) ) _code.Print( SuperuserLocale.Text( "Too long" ) );
		entry.FocusEditor();
		Pull();
	}

	void UpdateReset()
	{
		SetClass( "has-template", _draft.Html != "" || _draft.Css != "" );
	}

	void ClearTemplate()
	{
		System.Action reset = () =>
		{
			if ( IsDeleting || !IsValid ) return;
			_draft.Html = "";
			_draft.Css = "";
			_visual = true;
			_htmlCaret = 0;
			_cssCaret = 0;
			LoadSource( _language == "HTML" );
			UpdateReset();
			_owner.Edited( false );
		};
		_dialog = SuperuserModal.Confirm( this, SuperuserLocale.Text( "Remove template?" ), SuperuserLocale.Text( "Clear both HTML and CSS and keep the visual settings." ), SuperuserLocale.Text( "Remove" ), reset );
	}

	public void Pull()
	{
		if ( _language == "" ) return;
		var html = _language == "HTML";
		var text = _code.Text;
		if ( text == _displayed ) return;
		_displayed = text;
		// A CSS-first edit needs the same document the HTML tab would have shown.
		if ( _visual )
		{
			if ( html ) _draft.Css = _draft.Source( false );
			else _draft.Html = _draft.Source( true );
			_visual = false;
		}
		if ( html ) _draft.Html = text;
		else _draft.Css = text;
		UpdateReset();
		_owner.Edited( false );
	}

	SuperuserCodeProblem CheckSource( string source )
	{
		if ( _language == "" ) return null;
		_owner.Flush();
		var result = _draft.Markup;
		if ( _language == "CSS" && source != "" && _draft.Html == "" && _owner.Error != "" ) return new SuperuserCodeProblem { Message = _owner.Error };
		if ( result is null || result.Error == "" || result.ErrorSource != _language || result.Error != _owner.Error ) return null;
		var offset = result.ErrorOffset;
		return new SuperuserCodeProblem
		{
			Line = SuperuserCodeText.LineOf( source, offset ),
			Column = SuperuserCodeText.ColumnOf( source, offset ),
			Message = result.Error
		};
	}

	// Highlight plain characters only. Parsing, validation and binding are exclusively SBMarkup's job.
	int[] Highlight( string source )
	{
		var keys = new int[source.Length];
		var html = _language == "HTML";
		var tag = false;
		var binding = false;
		var value = false;
		char quote = '\0';
		for ( int i = 0; i < source.Length; i++ )
		{
			var c = source[i];
			if ( quote != '\0' ) { keys[i] = 4; if ( c == quote ) quote = '\0'; continue; }
			if ( c == '"' || c == '\'' ) { quote = c; keys[i] = 4; continue; }
			if ( html )
			{
				if ( c == '<' ) tag = true;
				if ( c == '{' ) binding = true;
				keys[i] = tag ? 1 : binding || c == '}' ? 6 : 0;
				if ( c == '>' ) tag = false;
				if ( c == '}' ) binding = false;
			}
			else
			{
				keys[i] = c == '{' || c == '}' || c == ';' || c == ':' ? 0 : !tag ? 6 : value ? 3 : 8;
				if ( c == '{' ) tag = true;
				if ( c == '}' ) tag = false;
				if ( c == ':' ) value = true;
				if ( c == ';' || c == '}' ) value = false;
			}
		}
		return keys;
	}

	public override void OnDeleted()
	{
		if ( _dialog is not null && _dialog.IsValid() ) _dialog.Close();
		base.OnDeleted();
	}
}
