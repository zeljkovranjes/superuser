/// <summary>One ordered card. Its controls stay attached when a part moves or folds.</summary>
public sealed class SBRecordPart : Sandbox.UI.Panel
{
	SBRecordInspector _editor;
	Sandbox.UI.Label _chevron;
	Sandbox.UI.Label _problem;
	Sandbox.UI.Panel _fields;
	SuperuserToggle _toggle;
	SuperuserIconButton _up;
	SuperuserIconButton _down;
	bool _open;
	public JsonObject Part { get; private set; }
	public SBRecordVariant Variant { get; private set; }

	public static string Icon( SBRecordVariant variant ) => SuperuserIcons.Glyph( variant.Icon ) == "" ? "module" : variant.Icon;

	public SBRecordPart( SBRecordInspector editor, JsonObject part )
	{
		_editor = editor;
		Part = part;
		Variant = editor.Owner.Schema.Variant( part["type"].GetValue<string>() );
		AddClass( "sb-stack record-card" );
		var bar = AddChild<Sandbox.UI.Panel>( "record-part-bar" );
		System.Action fold = () => { Expand( !_open ); };
		var head = bar.AddChild( new SuperuserButton( "", "ghost ui-content-row record-open", fold ) );
		head.Tooltip = Variant.Description;
		_chevron = SuperuserIcons.Add( head, "chevron-right" );
		SuperuserIcons.Add( head, Icon( Variant ) ).AddClass( "record-icon" );
		SuperuserText.Clip( head.AddChild( new Sandbox.UI.Label( Variant.Title, "record-name" ) ) );
		SuperuserStatusBadge.Add( head, Variant.Trigger, "muted" );
		var controls = bar.AddChild<Sandbox.UI.Panel>( "record-controls" );
		System.Action up = () => { editor.Move( this, -1 ); };
		System.Action down = () => { editor.Move( this, 1 ); };
		_up = controls.AddChild( new SuperuserIconButton( "chevron-up", SuperuserLocale.Text( "Move up" ), "", up ) );
		_down = controls.AddChild( new SuperuserIconButton( "chevron-down", SuperuserLocale.Text( "Move down" ), "", down ) );
		_toggle = controls.AddChild( new SuperuserToggle() );
		_toggle.Set( part["enabled"].GetValue<bool>(), false );
		SetClass( "record-off", !_toggle.Value );
		_toggle.Tooltip = SuperuserLocale.Text( "Enabled" );
		System.Action<bool> change = on =>
		{
			part["enabled"] = JsonValue.Create( on );
			SetClass( "record-off", !on );
			editor.RefreshQuick( Variant, on );
		};
		_toggle.Changed = change;
		System.Action remove = () => { editor.RemovePart( this ); };
		controls.AddChild( new SuperuserIconButton( "close", SuperuserLocale.Text( "Remove" ) + " " + Variant.Title, "", remove ) ).AddClass( "record-remove" );
	}

	public void PositionInList( int index, int count )
	{
		_up.SetEnabled( index > 0, "" );
		_down.SetEnabled( index + 1 < count, "" );
	}

	public void Flip() => _toggle.Flip();

	public void Expand( bool open )
	{
		if ( _open == open ) return;
		_open = open;
		SuperuserIcons.Set( _chevron, open ? "chevron-down" : "chevron-right" );
		if ( _fields is null )
		{
			_fields = AddChild<Sandbox.UI.Panel>( "sb-stack record-fields" );
			if ( Variant.Description != "" ) _fields.AddChild( new Sandbox.UI.Label( Variant.Description, "record-desc" ) );
			else if ( Variant.Fields.Count == 0 ) _fields.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "No additional settings." ), "record-desc" ) );
			var config = Part["config"] as JsonObject;
			foreach ( var field in Variant.Fields ) _fields.AddChild( new SBRecordFieldEditor( field, config, _editor.Owner.Tools ) );
		}
		_fields.SetClass( "hidden", !open );
	}

	public void Problem( string text )
	{
		if ( _problem is null )
		{
			if ( text == "" ) return;
			_problem = _fields.AddChild( new Sandbox.UI.Label( "", "record-notice error" ) );
			_fields.SetChildIndex( _problem, 0 );
		}
		_problem.Text = text;
		_problem.SetClass( "hidden", text == "" );
	}

	public void Flush()
	{
		if ( _fields is null ) return;
		foreach ( var panel in _fields.Children ) if ( panel is SBRecordFieldEditor binding ) binding.Flush();
	}
}
