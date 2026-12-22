/// <summary>Paired vertical bars mark tab stops, never text inserted into the program.</summary>
public sealed class SBStudioSnippet
{
	public string Text;
	public List<int> Stops = new List<int>();

	public SBStudioSnippet( string template, string indent )
	{
		var parts = template.Replace( "\n", "\n" + indent ).Split( '|' );
		var result = new StringBuilder();
		for ( int i = 0; i < parts.Length; i++ )
		{
			if ( i > 0 ) Stops.Add( result.Length );
			result.Append( parts[i] );
		}
		Text = result.ToString();
	}

	public static string Template( string kind, string id )
	{
		switch ( kind )
		{
			case "command": return "command \"|greet|\"(name:string) {\n\tperm:\"" + id + ".|greet|\";\n\t|print(name)|;\n}";
			case "event": return "on(\"|join|\")(p:player) {\n\t|print(p.name)|;\n}";
			case "data field": return "data player { |coins|:int = |0| @sync(\"|owner|\") }";
			case "HUD": return "gui.surface(\"|vitals|\", layer:\"hud\", anchor:\"|bottom-left|\", fps:10);\non(\"gui.render\")(surface:string) {\n\tgui.text(|local.health()|);\n}";
			case "panel": return "gui.surface(\"|panel|\", layer:\"panel\", width:400, height:300);\non(\"gui.render\")(surface:string) {\n\tgui.button(\"close\", \"|Close|\");\n}\non(\"gui.click\")(surface:string, id:string) { if id == \"close\" { gui.hide(surface) } }";
			case "chatbox": return "gui.surface(\"|chat|\", layer:\"panel\", anchor:\"bottom-left\");\ngui.replaces(\"chat\");\non(\"gui.chat\")(sender, name, channel, text) { gui.set(\"line\", name + \": \" + text) }\non(\"gui.render\")(surface) {\n\tgui.text(gui.get(\"line\"));\n\tgui.entry(\"input\", \"\", placeholder:\"|Say something|\");\n}\non(\"gui.submit\")(surface, id, value) { if id == \"input\" { gui.say(value) } }";
			case "scoreboard": return "gui.surface(\"|scores|\", layer:\"panel\", fps:2);\ngui.replaces(\"scoreboard\");\non(\"gui.render\")(surface) {\n\tfor i in 0..local.players() {\n\t\tif i >= |24| { break }\n\t\tgui.text(local.name(local.at(i)));\n\t}\n}";
			case "nametag": return "gui.surface(\"plate\", layer:\"nameplate\");\non(\"join\")(p) { tag.player(p.id, \"plate\", p, 60) }\non(\"start\")() { timers.every(|30|, \"plates\") }\non(\"timer\")(key) {\n\tif key != \"plates\" { return }\n\tfor i in 0..people.count() {\n\t\tif i >= 32 { break }\n\t\tlet p = people.at(i)\n\t\ttag.player(p.id, \"plate\", p, 60)\n\t}\n}\non(\"gui.subject\")(surface, p) { gui.set(\"who\", local.name(p)) }\non(\"gui.render\")(surface) { gui.text(gui.get(\"who\")) }";
			case "keybind": return "bind.key(\"details\", \"|k|\", \"|Details|\");\ngui.surface(\"details\", layer:\"panel\", key:\"details\");\non(\"gui.render\")(surface) { gui.text(\"|Details|\") }";
			case "C menu entry": return "command \"inspect\"() { perm:\"" + id + ".inspect\"; |print(caller.name)| }\nmenu.context(\"|Inspect|\", \"inspect\", icon:\"|search|\");";
		}
		return "";
	}
}
