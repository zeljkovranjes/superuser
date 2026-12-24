/// <summary>Selection belongs to the filter model. Reflect it after a click or an external reset.</summary>
public static class SuperuserFilterChip
{
	public static SuperuserButton Add( Sandbox.UI.Panel parent, string label, string tip, System.Action click )
	{
		var chip = parent.AddChild( new SuperuserButton( label, "superuser-filter-chip", click ) );
		chip.Tooltip = tip;
		return chip;
	}

	public static SuperuserButton Removable( Sandbox.UI.Panel parent, string tip, System.Action clear )
	{
		var chip = Add( parent, "", tip, clear );
		chip.AddClass( "removable" );
		SuperuserIcons.Add( chip, "close" );
		SetActive( chip, true );
		return chip;
	}

	public static void SetActive( SuperuserButton chip, bool active )
	{
		chip.SetClass( "active", active );
	}
}
