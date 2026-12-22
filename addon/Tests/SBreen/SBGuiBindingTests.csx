public sealed class SBGuiBindingTests : SBHost
{
	const string Id = "76561198000000001";
	public override string Value( string steamId, string key ) => steamId != Id ? "" : key == "race:laps" ? "3" : key == "name" ? "{max}" : "";

	public static List<string> Draw()
	{
		var failures = new List<string>();
		var program = SBCompiler.Compile( "module \"racing\" {} settings { show:bool=true } gui.surface(\"racer\",layer:\"nameplate\") "
			+ "on(\"gui.open\")(s){ gui.gate(\"racer\",\"show\") gui.schema(\"swatch:color=#112233\") gui.preset(\"Sun\",\"{\\\"swatch\\\":\\\"#ffee22\\\"}\") } "
			+ "on(\"gui.render\")(s){ gui.use(\"Sun\") gui.portrait(\"\",\"image\") gui.styled(gui.value(\"name\"),\"\",\"title\") "
			+ "gui.text(gui.format(\"{name}: {value} {unknown}\",\"race:laps\",\"—\",maximum:4,format:\"percent\"),\"\",\"result\") "
			+ "gui.segments(1.1,90,\"\",\"bar\") gui.css(\"color:{swatch}\") gui.line(0,0,3,4,2,\"#ffffff\",\"path\") }" );
		if ( program.MinSuperuser != "0.1.20" || program.Gui.Gates["racer"] != "show" ) failures.Add( "A guarded surface lost its gate or install floor." );
		var client = SBCompiler.Compile( program.GuiSource );
		var run = new SBGuiRun( client, client.Gui.Surfaces["racer"], new SBGuiState(), new SBGuiBindingTests() );
		run.Designs = new SBDesignSession( client.Gui.Designs );
		run.Subject = Id;
		run.Fire( "gui.open", SBDataValue.Text( "racer" ) );
		run.Render( 1 );
		var nodes = run.Tree.Nodes;
		if ( nodes["result"].Text != "{max}: 75% —" || nodes["image"].Text != Id || nodes["title"].Text != "{max}" ) failures.Add( "A subject value was expanded twice, fabricated, or bound to a different subject." );
		if ( nodes["bar"].Value != 1 || nodes["bar"].Columns != 24 || nodes["bar"].Inline["color"] != "#ffee22" ) failures.Add( "A segmented meter escaped its bounds or missed the linked palette." );
		var line = nodes["path"].Inline;
		if ( line["width"] != "5px" || line["left"] != "-1px" || line["top"] != "1px" ) failures.Add( "The line is not centered on its endpoints." );
		return failures;
	}

	public static List<string> Draft()
	{
		var failures = new List<string>();
		var program = SBCompiler.Compile( "module \"guide\" {} gui.surface(\"canvas\",layer:\"panel\") "
			+ "on(\"gui.open\")(s){gui.schema(\"left:int:0:30=3\")} on(\"gui.drag\")(s,id,x,y){gui.edit(\"set\",\"left\",gui.number(\"left\")+x)} "
			+ "on(\"gui.render\")(s){gui.region(\"frame\") gui.region(\"canvas\") gui.box(\"\",\"square\") gui.css(\"position:absolute;left:{left}px\") gui.grip(\"move\",true) gui.end() gui.end() gui.end()}" );
		var run = new SBGuiRun( program, program.Gui.Surfaces["canvas"], new SBGuiState(), null );
		run.Workbench = true;
		run.Designs = new SBDesignSession( program.Gui.Designs );
		run.Render( 1 );
		var node = run.Tree.Nodes["square"];
		if ( node.Grip != "move" || !node.Resize ) failures.Add( "The preview lost its drag action." );
		run.Fire( "gui.drag", SBDataValue.Text( "canvas" ), SBDataValue.Text( "move" ), SBDataValue.Number( 7 ), SBDataValue.Number( 4 ) );
		if ( !run.Render( 2 ) || run.Tree.Nodes["square"].Inline["left"] != "10px" || run.Designs.Active.Get( "left" ) != "3" ) failures.Add( "The drag did not redraw, or mutated the live value." );
		var rejected = false;
		try { SBGuiCss.Parse( SBGuiBinding.Css( "background:url(https://example.org)", null, "" ) ); }
		catch ( Exception error ) { rejected = error.Message.Contains( "unsupported" ); }
		if ( !rejected ) failures.Add( "Runtime CSS accepted a resource loader." );
		return failures;
	}

	public static List<string> Run()
	{
		var failures = Draw();
		failures.AddRange( Draft() );
		return failures;
	}
}
