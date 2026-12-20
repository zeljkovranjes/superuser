/// <summary>
/// The MOTD editor's Sass pane: the admin's own Sass (SCSS, as s&amp;box's .scss files), typed in a code field and applied to the preview as it is typed
/// (it comes after what the controls set, so it can change anything), a line saying what is wrong with it (unclosed
/// braces, brackets or quotes, with the line), and, folded away, the SCSS the controls make, read-only, with a button to
/// copy it into the field as a starting point. <see cref="Changed"/> gets the field's text when it changed.
/// </summary>
public sealed class SuperuserMotdCode : Sandbox.UI.Panel
{
	SuperuserTextField _field;
	Sandbox.UI.Label _problem;
	Sandbox.UI.Label _generated;
	Sandbox.UI.Panel _generatedBox;
	string _shown = "";
	bool _generatedOpen;

	public System.Action<string> Changed { get; set; }

	/// <summary>Pops the pane out into a window of its own, or back.</summary>
	public System.Action PopOut { get; set; }

	public SuperuserMotdCode()
	{
		AddClass( "motd-sass-editor" );
		var head = AddChild<Sandbox.UI.Panel>( "motd-sass-bar" );
		head.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Custom Sass" ) ) ).AddClass( "motd-sass-title" );
		_problem = SuperuserText.Clamp( head.AddChild( new Sandbox.UI.Label( "" ) ), 2, 18f );
		_problem.AddClass( "motd-sass-problem" );
		System.Action pop = () => { if ( PopOut is not null ) PopOut.Invoke(); };
		head.AddChild( new SuperuserIconButton( "pop-out", "Pop out", "", pop ) );
		_field = AddChild( new SuperuserTextField() );
		_field.AddClass( "superuser-field" );
		_field.Multiline = true;
		_field.MaxLength = SuperuserMotdDocument.MostCss;
		_field.Placeholder = ".motd-title {\n\tcolor: #ffcc00;\n}";
		_field.AddClass( "motd-sass-field" );
		var hint = AddChild( new Sandbox.UI.Label( "Classes: " + SuperuserMotdSheet.Classes + ", and a block's own class." ) );
		hint.AddClass( "motd-sass-hint" );
		BuildGenerated();
	}

	void BuildGenerated()
	{
		var row = AddChild<Sandbox.UI.Panel>( "motd-sass-bar" );
		System.Action toggle = ToggleGenerated;
		row.AddChild( new SuperuserButton( "What the controls make", "ghost", toggle ) );
		System.Action copy = CopyGenerated;
		row.AddChild( new SuperuserButton( "Copy it in", "ghost", copy ) );
		_generatedBox = AddChild<Sandbox.UI.Panel>( "motd-sass-output superuser-scroll" );
		_generatedBox.Style.Display = Sandbox.UI.DisplayMode.None;
		_generated = _generatedBox.AddChild( new Sandbox.UI.Label( "" ) );
	}

	void ToggleGenerated()
	{
		_generatedOpen = !_generatedOpen;
		_generatedBox.Style.Display = _generatedOpen ? Sandbox.UI.DisplayMode.Flex : Sandbox.UI.DisplayMode.None;
	}

	/// <summary>Shows <paramref name="document"/>'s custom SCSS (when it isn't what is typed already) and what its controls make.</summary>
	public void Show( SuperuserMotdDocument document )
	{
		_generated.Text = SuperuserMotdSheet.Generated( document );
		if ( (_field.Text ?? "") != document.Css )
		{
			_field.Text = document.Css;
			_shown = document.Css;
		}

		Check( document.Css );
	}

	// The controls' SCSS goes after what is typed: a copy to change
	void CopyGenerated()
	{
		var text = _field.Text ?? "";
		var added = (text.Trim() == "" ? "" : text.TrimEnd() + "\n\n") + _generated.Text;
		if ( added.Length > SuperuserMotdDocument.MostCss ) return;
		_field.Text = added;
	}

	public override void Tick()
	{
		base.Tick();
		var text = _field.Text ?? "";
		if ( text == _shown ) return;
		_shown = text;
		Check( text );
		if ( Changed is not null ) Changed.Invoke( text );
	}

	void Check( string text )
	{
		var problem = SuperuserMotdSheet.Problem( text );
		_problem.Text = problem ?? (text.Trim() == "" ? "" : "Looks fine.");
		_problem.SetClass( "error", problem is not null );
	}
}
