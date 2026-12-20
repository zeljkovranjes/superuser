/// <summary>
/// A focusable icon button with a <see cref="SuperuserIcons"/> glyph. Its tooltip names the action,
/// shortcut, and reason when disabled.
/// </summary>
public sealed class SuperuserIconButton : Sandbox.UI.Panel
{
	Sandbox.UI.Label _icon;
	string _name;
	string _shortcut;
	System.Action _action;
	bool _enabled = true;

	/// <param name="icon">An icon name (a file name in Assets/ui/actions without ".svg").</param>
	/// <param name="name">What it does, for the tooltip ("Undo").</param>
	/// <param name="shortcut">Its key ("Ctrl+Z"), or "" for none.</param>
	public SuperuserIconButton( string icon, string name, string shortcut, System.Action action )
	{
		_name = name;
		_shortcut = shortcut;
		_action = action;
		AcceptsFocus = true;
		AddClass( "superuser-icon-button" );
		_icon = SuperuserIcons.Add( this, icon );
		TooltipClass = "superuser-tooltip";
		ShowTip( "" );
	}

	/// <summary>The compact plus shared by list toolbars. The caller controls visibility.</summary>
	public static SuperuserIconButton Plus( Sandbox.UI.Panel toolbar, System.Action action )
	{
		var button = toolbar.AddChild( new SuperuserIconButton( "add", "", "", action ) );
		button.AddClass( "toolbar-add hidden" );
		return button;
	}

	/// <summary>Paired editor actions. The caller enables the checkmark when the draft is safe to save.</summary>
	public static SuperuserIconButton SaveCancel( Sandbox.UI.Panel toolbar, System.Action save, System.Action cancel )
	{
		toolbar.AddChild( new SuperuserIconButton( "close", SuperuserLocale.Text( "Cancel" ), "", cancel ) ).AddClass( "inline-remove" );
		return Confirm( toolbar, "Save", save );
	}

	public static SuperuserIconButton Confirm( Sandbox.UI.Panel toolbar, string label, System.Action action )
	{
		var button = toolbar.AddChild( new SuperuserIconButton( "check", SuperuserLocale.Text( label ), "", action ) );
		button.AddClass( "inline-remove confirm-check" );
		return button;
	}

	public void SetIcon( string icon )
	{
		SuperuserIcons.Set( _icon, icon );
	}

	/// <summary>A toggle's state: the icon on a selected surface.</summary>
	public bool Active
	{
		get => HasClass( "active" );
		set => SetClass( "active", value );
	}

	/// <summary>Enables it, or disables it with the reason shown in its tooltip.</summary>
	public void SetEnabled( bool enabled, string reason )
	{
		_enabled = enabled;
		AcceptsFocus = enabled;
		SetClass( "disabled", !enabled );
		ShowTip( enabled ? "" : reason );
	}

	/// <summary>Renames it (a toggle whose action changes: "Light theme" / "Dark theme").</summary>
	public void Rename( string name )
	{
		_name = name;
		ShowTip( "" );
	}

	void ShowTip( string reason )
	{
		var tip = _shortcut != "" ? _name + " (" + _shortcut + ")" : _name;
		Tooltip = reason != "" ? tip + "\n" + reason : tip;
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var key = e.Button.ToLowerInvariant();
		if ( key == "space" || key == "enter" || key == "pad_enter" )
		{
			e.StopPropagation = true;
			if ( _enabled && _action is not null ) _action();
			return;
		}
		base.OnButtonTyped( e );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		e.StopPropagation();
		if ( _enabled && _action is not null ) _action();
	}
}
