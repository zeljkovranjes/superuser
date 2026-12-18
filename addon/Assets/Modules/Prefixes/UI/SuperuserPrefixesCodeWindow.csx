/// <summary>
/// The effect code editor for one part of the prefix being edited ("tag" or "name"), in its own window over the menu:
/// the kit's code editor with the effect language's colours and checks, a picker to start from a template or copy a
/// preset, and a footer that says what the preview runs. Each edit (once typing pauses) goes to the editor's draft, so
/// the live preview follows; a script with a mistake keeps the last good preview. Ctrl+S or Save saves the prefix.
/// </summary>
public sealed class SuperuserPrefixesCodeWindow
{
	SuperuserPrefixesEditor _editor;
	SuperuserCodeEditor _code;
	SuperuserWindow _guide;
	string _part;

	public SuperuserWindow Window { get; private set; }

	public SuperuserPrefixesCodeWindow( SuperuserPrefixesEditor editor, string part )
	{
		_editor = editor;
		_part = part;
		Window = new SuperuserWindow( SuperuserLocale.Text( part == "tag" ? "Tag effect" : "Name effect" ), "prefixes/code", 420f, 320f, 640f, 460f, true );
		Window.StyleSheet.Load( SuperuserPrefixesSection.StyleSheetPath );
		System.Action close = Close;
		Window.AddClose( close );
		var start = Window.Tools.AddChild( new SuperuserDropdown() );
		start.AddClass( "prefixes-code-start" );
		start.Add( "", "Start from…" );
		SuperuserPrefixesCode.AddChoices( start, SuperuserPrefixEffectPresets.Templates(), "t:", "Animated templates", "Static templates" );
		SuperuserPrefixesCode.AddChoices( start, SuperuserPrefixEffectPresets.All(), "p:", "Animated presets", "Static presets" );
		start.Set( "", false );
		System.Action<string> picked = value => { Start( start, value ); };
		start.Changed = picked;
		System.Action docs = ToggleGuide;
		Window.Tools.AddChild( new SuperuserIconButton( "help", SuperuserLocale.Text( "Prefix effect docs: example, variables and functions" ), "", docs ) );
		Window.Body.AddClass( "flush" );
		_code = Window.Body.AddChild( new SuperuserCodeEditor( SuperuserPrefixEffectProgram.MaximumSourceLength ) );
		System.Func<string, int[]> highlight = source => SuperuserPrefixesCode.Highlight( source );
		_code.Highlight = highlight;
		System.Func<string, SuperuserCodeProblem> check = source => SuperuserPrefixesCode.Check( source );
		_code.Check = check;
		System.Action<string> changed = Changed;
		_code.Changed = changed;
		System.Action<string> saved = Saved;
		_code.Saved = saved;
		_code.Load( editor.Source( part ) );
	}

	public bool IsValid() => Window is not null && Window.IsValid() && !Window.IsDeleting;

	void Start( SuperuserDropdown start, string value )
	{
		if ( value == "" ) return;
		var id = value.Substring( 2 );
		var list = value.StartsWith( "t:" ) ? SuperuserPrefixEffectPresets.Templates() : SuperuserPrefixEffectPresets.All();
		foreach ( var preset in list )
		{
			if ( preset.Id != id ) continue;
			_code.Code.Rewrite( preset.Source );
			break;
		}

		start.Set( "", false );
	}

	// A script that compiles becomes the part's style; a mistake keeps the last good one in the preview
	void Changed( string text )
	{
		if ( SuperuserPrefixesCode.Check( text ) is not null ) return;
		_editor.SetStyle( _part, text );
	}

	void Saved( string text )
	{
		if ( SuperuserPrefixesCode.Check( text ) is not null )
		{
			_code.Print( "Fix the mistake first" );
			return;
		}

		_editor.SetStyle( _part, text );
		_editor.SaveNow();
	}

	void ToggleGuide()
	{
		if ( _guide is not null && _guide.IsValid() )
		{
			CloseGuide();
			return;
		}

		_guide = new SuperuserWindow( "Prefix effect docs", "superuser/windows/prefix-docs.json", 380f, 300f, 480f, 440f, true );
		System.Action close = CloseGuide;
		_guide.AddClose( close );
		_guide.Body.AddChild( new SuperuserPrefixesGuide() );
		SuperuserMenuSections.Adopt( Window, _guide );
	}

	void CloseGuide()
	{
		if ( _guide is not null && _guide.IsValid() ) _guide.Delete( true );
		_guide = null;
	}

	/// <summary>Escape dismisses the guide before the editor.</summary>
	public void Back()
	{
		if ( _guide is not null && _guide.IsValid() ) CloseGuide();
		else Close();
	}

	public void Close()
	{
		CloseGuide();
		if ( Window is not null && Window.IsValid() ) Window.Delete( true );
		Window = null;
	}
}
