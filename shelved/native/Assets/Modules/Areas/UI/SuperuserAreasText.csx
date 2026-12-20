/// <summary>The Area Manager's words for each rule: its name and one line on what it does.</summary>
public static class SuperuserAreasText
{
	public static string RuleTitle( string kind )
	{
		switch ( kind )
		{
			case "entry": return "Entry";
			case "safe": return "Safe zone";
			case "damage": return "Damage over time";
			case "props": return "Props";
			case "tools": return "Tools";
			case "physgun": return "Physgun";
			case "weapons": return "Weapons";
			case "noclip": return "Noclip";
			case "vehicles": return "Vehicles";
		}
		return "Welcome title";
	}

	public static string RuleHint( string kind )
	{
		switch ( kind )
		{
			case "entry": return "Keeps players out; they are put back where they stood.";
			case "safe": return "Stops damage, blasts and forced grabs.";
			case "damage": return "Hurts players inside every second.";
			case "props": return "Stops spawning or carrying props inside.";
			case "tools": return "Stops toolgun modes inside.";
			case "physgun": return "Stops grabbing with the physgun.";
			case "weapons": return "Stops weapons inside.";
			case "noclip": return "Turns noclip off inside.";
			case "vehicles": return "Keeps vehicles out.";
		}
		return "Shows the title on entry and the exit message.";
	}
}
