/// <summary>Return the live entry so the owner can read text, focus it and handle shortcuts.</summary>
public static class SuperuserSearchInput
{
	public static SuperuserTextField Plain( Sandbox.UI.Panel parent, string placeholder, string tip, int maxLength )
	{
		var field = parent.AddChild( new SuperuserTextField() );
		field.AddClass( "superuser-field" );
		field.Placeholder = placeholder;
		field.Tooltip = tip;
		field.TooltipClass = "superuser-tooltip";
		field.MaxLength = maxLength;
		return field;
	}

	/// <summary>The icon opens the owner's search action; the slash hint focuses the entry.</summary>
	public static SuperuserUserPickerField Compact( Sandbox.UI.Panel parent, string placeholder, string iconTip, System.Action iconClick, System.Func<string, bool> keys )
	{
		var search = parent.AddChild<Sandbox.UI.Panel>( "superuser-search-field superuser-compact-search" );
		var icon = SuperuserIcons.Add( search, "search" );
		icon.AddClass( "search-trigger" );
		icon.Tooltip = iconTip;
		icon.AddEventListener( "onclick", iconClick );
		var field = search.AddChild( new SuperuserUserPickerField() );
		field.AddClass( "superuser-search" );
		field.Placeholder = placeholder;
		field.MaxLength = 256;
		field.Keys = keys;
		var hint = search.AddChild( new Sandbox.UI.Label( "/", "superuser-kbd" ) );
		System.Action focus = () => { field.Focus(); };
		hint.AddEventListener( "onclick", focus );
		return field;
	}
}
