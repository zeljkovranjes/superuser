public static class SBWorkbenchTests
{
	const string Header = "module \"desk\" {} ";
	const string Page = "ui.page(\"Studio\",perm:\"desk.manage\") ";
	const string Bench = "ui.workbench(\"tools\",perm:\"desk.manage\") ";
	const string Panel = "gui.surface(\"tools\",layer:\"panel\",perm:\"desk.manage\") ";
	const string Frame = "gui.region(\"frame\",\"Draft\",\"root\") ";
	const string Canvas = "gui.region(\"canvas\") gui.end() ";
	const string End = "gui.end() ";

	public static List<string> Example()
	{
		var failures = new List<string>();
		var viewOnly = SBCompiler.Compile( Header + Page + Bench + "ui.end() " + Panel + "on(\"gui.render\")(s){gui.text(s)}" );
		if ( viewOnly.MinSuperuser != "0.1.19" ) failures.Add( "A workbench view alone must require a host with workbench support." );
		var source = Header + Page + Bench + "ui.end() " + Panel
			+ "on(\"gui.open\")(s){gui.set(\"mode\",\"above\")} on(\"gui.change\")(s,id,v){gui.set(id,v)} "
			+ "on(\"gui.render\")(s){" + Frame
			+ "gui.region(\"toolbar\") gui.field(\"preset\",\"choice\",\"Preset\",\"\",options:\"one|Compact,two|Wide\") gui.end() "
			+ "gui.region(\"layers\") gui.field(\"row\",\"layer\",\"Title\",true) gui.end() "
			+ "gui.region(\"inspector\") gui.region(\"section\",\"Layout\",\"layout\") "
			+ "gui.field(\"mode\",\"icons\",\"Anchor\",gui.get(\"mode\"),options:\"above|top,below|bottom\") "
			+ "gui.field(\"size\",\"slider\",\"Scale\",0.75,min:0.25,max:2.5) gui.end() gui.end() "
			+ "gui.region(\"screen\",\"Preview\",\"stage\") gui.box() gui.text(gui.get(\"mode\"),\"\",\"sample\") gui.end() gui.end() "
			+ "gui.region(\"footer\") gui.region(\"tools\") gui.field(\"save\",\"action\",\"Save\",\"primary\") gui.end() gui.end() gui.end()}";
		var program = SBCompiler.Compile( source );
		var pages = SBViewWire.Tree( program, new Dictionary<string, string>() );
		if ( pages.Count != 1 || pages[0].Children.Count != 1 || pages[0].Children[0].Surface != "tools" ) failures.Add( "Studio page did not project its surface." );
		var projected = SBCompiler.Compile( program.GuiSource );
		var grant = SBGuiGrant.Input | projected.Gui.Surfaces["tools"].Bit;
		if ( !SBWorkbenchRules.Granted( projected, "tools", "desk.manage", grant, Guid.NewGuid() ) ) failures.Add( "A permitted panel lost its grant during client projection." );
		var run = new SBGuiRun( projected, projected.Gui.Surfaces["tools"], new SBGuiState(), new SBGuiReadout() ) { Workbench = true };
		var id = SBDataValue.Text( "tools" );
		run.Fire( "gui.open", id );
		run.Render( 1 );
		var mode = run.Tree.Nodes["mode"];
		if ( mode.Parent != "layout" || mode.Caption != "Anchor" || run.Tree.Nodes["sample"].Text != "above" || !SBWorkbenchRules.Valid( mode )
			|| !SBWorkbenchRules.Valid( run.Tree.Nodes["size"] ) || !SBWorkbenchRules.Valid( run.Tree.Nodes["preset"] ) ) failures.Add( "A keyed option or typed range failed after render." );
		var option = mode.Choices[1];
		run.Fire( "gui.change", id, SBDataValue.Text( "mode" ), SBDataValue.Text( SBWorkbenchRules.Key( option ) ) );
		run.Render( 2 );
		if ( SBWorkbenchRules.Label( option ) != "bottom" || run.Tree.Nodes["sample"].Text != "below" || run.Tree.Created != 0 ) failures.Add( "Choice label/index leaked into the draft or recreated the editor." );
		return failures;
	}

	// A page that is drawn over several frames shows what one pass shows, and an edit in between is never lost.
	static void Slices( List<string> failures )
	{
		var program = SBCompiler.Compile( SBCompiler.Compile( Header + Page + Bench + "ui.end() " + Panel
			+ "on(\"gui.open\")(s){gui.set(\"name\",\"old\")} on(\"gui.change\")(s,id,v){gui.set(id,v)} on(\"gui.render\")(s){" + Frame
			+ "gui.region(\"inspector\") for i in 0..20 { gui.field(\"f\"+i,\"text\",\"Field\",gui.get(\"name\")) } gui.end() "
			+ "gui.region(\"screen\",\"Preview\",\"stage\") gui.box() gui.text(gui.get(\"name\"),\"\",\"sample\") gui.end() gui.end() gui.end()}" ).GuiSource );
		var id = SBDataValue.Text( "tools" );
		var run = new SBGuiRun( program, program.Gui.Surfaces["tools"], new SBGuiState(), new SBGuiReadout() ) { Workbench = true };
		run.Fire( "gui.open", id );
		var frames = 1;
		while ( !run.Render( 1, 1 ) && frames < 1000 ) frames++;
		if ( frames < 20 || run.Tree.Nodes["f19"].Text != "old" || run.Tree.Nodes["sample"].Text != "old" || run.Pending ) failures.Add( "A page drawn in steps differs from one drawn at once, after " + frames + " steps." );
		run.Fire( "gui.change", id, SBDataValue.Text( "name" ), SBDataValue.Text( "new" ) );
		for ( int i = 0; i < 8; i++ ) if ( run.Render( 2, 1 ) ) failures.Add( "The page finished before its last step." );
		run.Fire( "gui.change", id, SBDataValue.Text( "name" ), SBDataValue.Text( "newest" ) );
		if ( run.Drawing || !run.Pending || run.Tree.Nodes.Count != 25 ) failures.Add( "An edit met a half drawn page." );
		if ( !run.Render( 2, 1 ) ) failures.Add( "The page an edit completed was never shown." );
		for ( int i = 0; i < 1000 && run.Pending; i++ ) run.Render( 3, 1 );
		if ( run.Tree.Nodes["f0"].Text != "newest" || run.Tree.Nodes["f19"].Text != "newest" || run.Tree.Nodes["sample"].Text != "newest" ) failures.Add( "An edit made while the page was drawing got lost." );
	}

	static void Reject( List<string> failures, string source )
	{
		try { SBCompiler.Compile( source ); }
		catch ( Exception ) { return; }
		failures.Add( "Accepted invalid workbench: " + source );
	}

	static void Permissions( List<string> failures )
	{
		Reject( failures, Header + Panel + Bench );
		Reject( failures, Header + Page + Bench );
		Reject( failures, Header + Panel + Page + "ui.workbench(\"tools\")" );
		Reject( failures, Header + Panel + Page + "ui.workbench(\"tools\",perm:\"desk.other\")" );
		Reject( failures, Header + Panel + Page + "ui.card(\"Nested\") " + Bench );
		Reject( failures, Header + Panel + Page + Bench + Bench );
		Reject( failures, Header + Panel + Page + "ui.end() ui.richText(\"Body\") " + Bench );
		Reject( failures, "module \"desk\" {sidebar:false} " + Panel + Page + Bench );
		Reject( failures, Header + Panel.Replace( "panel", "hud" ) + Page + Bench );
		Reject( failures, Header + Panel.Replace( "desk.manage", "desk.other" ) + Page + Bench );
		var program = SBCompiler.Compile( Header + "gui.surface(\"hud\",layer:\"hud\") " + Panel + Page + Bench );
		var version = Guid.NewGuid();
		if ( !SBWorkbenchRules.Live( version, version, 258, 258, false, true, false, false )
			|| SBWorkbenchRules.Live( version, Guid.NewGuid(), 258, 258, false, true, false, false )
			|| SBWorkbenchRules.Live( version, version, 0, 258, false, true, false, false )
			|| SBWorkbenchRules.Live( version, version, 258, 258, true, true, false, false )
			|| SBWorkbenchRules.Live( version, version, 258, 258, false, false, false, false )
			|| SBWorkbenchRules.Live( version, version, 258, 258, false, true, true, false )
			|| SBWorkbenchRules.Live( version, version, 258, 258, false, true, false, true ) ) failures.Add( "A hidden, revoked, paused or obstructed lease could still edit." );
		var limited = SBCompiler.Compile( SBGuiSource.Filter( program, 1 ) );
		if ( SBWorkbenchRules.Granted( limited, "tools", "desk.manage", 257, version ) ) failures.Add( "Surface removal reused the public HUD bit." );
		if ( SBWorkbenchRules.Granted( program, "tools", "desk.manage", SBGuiGrant.Input | 1, version )
			|| SBWorkbenchRules.Granted( program, "tools", "desk.manage", 2, version )
			|| SBWorkbenchRules.Granted( program, "tools", "desk.manage", SBGuiGrant.Input | 2, Guid.Empty )
			|| SBWorkbenchRules.Granted( program, "tools", "desk.other", SBGuiGrant.Input | 2, version )
			|| SBWorkbenchRules.Granted( program, "hud", "", SBGuiGrant.Input | 1, version ) ) failures.Add( "An unrelated, missing or expired grant authorized a workbench." );
		var wire = "{\"kind\":\"ui.page\",\"id\":\"sb.desk.vp0\",\"index\":0,\"args\":[\"perm\",\"desk.manage\"],\"children\":[{\"kind\":\"ui.workbench\",\"id\":\"sb.desk.v1\",\"index\":0,\"args\":[\"0\",\"tools\",\"perm\",\"desk.manage\"]}]}";
		if ( SBViewWire.Read( SuperuserJson.Parse( wire ), "desk", 0 ) is null
			|| SBViewWire.Read( SuperuserJson.Parse( wire.Replace( "ui.page", "ui.card" ) ), "desk", 0 ) is not null
			|| SBViewWire.Read( SuperuserJson.Parse( wire.Replace( "desk.manage\"],\"children", "desk.other\"],\"children" ) ), "desk", 0 ) is not null ) failures.Add( "Projected workbench escaped its enclosing permission." );
	}

	static void BadTree( List<string> failures, string body )
	{
		var program = SBCompiler.Compile( Header + Panel + "on(\"gui.render\")(s){" + body + "}" );
		var run = new SBGuiRun( program, program.Gui.Surfaces["tools"], new SBGuiState(), new SBGuiReadout() ) { Workbench = true };
		try { run.Render( 1 ); }
		catch ( Exception ) { if ( run.Closed ) return; }
		failures.Add( "Invalid studio hierarchy stayed open: " + body );
	}

	static void Limits( List<string> failures )
	{
		BadTree( failures, Canvas );
		BadTree( failures, Frame + Canvas + "gui.region(\"screen\") " + End + End );
		BadTree( failures, Frame + Canvas + "gui.region(\"Toolbar\") " + End + End );
		BadTree( failures, Frame + Canvas + "gui.region(\"section\") " + End + End );
		BadTree( failures, Frame + "gui.region(\"canvas\") gui.field(\"x\",\"text\",\"Title\",\"\") " + End + End );
		BadTree( failures, Frame + Canvas + End + "gui.text(\"outside\")" );
		BadTree( failures, Frame + Canvas );
		var tree = new SBGuiTree { Workbench = true };
		var definition = new SBGuiDefinition();
		var named = new Dictionary<string, SBValue>();
		var text = new List<SBValue> { SBDataValue.Text( "x" ) };
		tree.Begin();
		for ( int i = 0; i < 256; i++ ) tree.Add( definition, "gui.text", text, named );
		try { tree.Add( definition, "gui.text", text, named ); failures.Add( "Allowed more than 256 studio nodes." ); }
		catch ( Exception ) { }
		tree.Begin();
		text[0] = SBDataValue.Text( new string( 'x', 4096 ) );
		for ( int i = 0; i < 16; i++ ) tree.Add( definition, "gui.text", text, named );
		try { tree.Add( definition, "gui.text", text, named ); failures.Add( "Allowed more than 65536 studio characters." ); }
		catch ( Exception ) { }
	}

	static void Fields( List<string> failures )
	{
		var field = new SBGuiNode { Kind = "gui.field", Field = "number", Caption = "Zoom", Hint = "", Text = "-1.25", Low = -1.25, High = 0.5 };
		if ( !SBWorkbenchRules.Valid( field ) || !SBWorkbenchRules.Number( field, "0.5" ) || SBWorkbenchRules.Number( field, "0.51" )
			|| SBWorkbenchRules.Number( field, "-1.26" ) || SBWorkbenchRules.Number( field, "NaN" ) ) failures.Add( "Decimal range validation did not respect the inclusive bounds." );
		field.High = field.Low;
		if ( SBWorkbenchRules.Valid( field ) ) failures.Add( "Accepted an empty numeric range." );
		field.High = 1000001;
		if ( SBWorkbenchRules.Valid( field ) ) failures.Add( "Accepted an unbounded number field." );
		field.Field = "choice";
		field.Text = "1";
		field.Choices = new string[32];
		for ( int i = 0; i < field.Choices.Length; i++ ) field.Choices[i] = i + "|Option";
		if ( !SBWorkbenchRules.Valid( field ) ) failures.Add( "Rejected 32 distinct option keys." );
		field.Choices[31] = "1|Duplicate";
		if ( SBWorkbenchRules.Valid( field ) ) failures.Add( "Duplicate key would select the wrong option." );
		field.Choices = new string[33];
		for ( int i = 0; i < field.Choices.Length; i++ ) field.Choices[i] = i.ToString();
		if ( SBWorkbenchRules.Valid( field ) ) failures.Add( "Accepted 33 choices." );
		field.Field = "color";
		field.Text = "#ff9911aa";
		if ( !SBWorkbenchRules.Valid( field ) ) failures.Add( "Alpha color could not be edited." );
		field.Text = "#12345g";
		if ( SBWorkbenchRules.Valid( field ) ) failures.Add( "Invalid color enabled a picker." );
		field.Field = "toggle";
		field.Text = "on";
		if ( SBWorkbenchRules.Valid( field ) ) failures.Add( "A non-boolean toggle was enabled." );
		field.Field = "unknown";
		if ( SBWorkbenchRules.Valid( field ) ) failures.Add( "Unknown control was enabled." );
		field.Field = "text";
		field.Text = "A\nB";
		if ( SBWorkbenchRules.Valid( field ) || SBWorkbenchRules.Text( "A\u202eB", 12, false ) ) failures.Add( "A field could hide its displayed text." );
		field.Text = new string( 'x', 1024 );
		if ( !SBWorkbenchRules.Valid( field ) ) failures.Add( "Text boundary was not editable." );
		field.Text += "x";
		if ( SBWorkbenchRules.Valid( field ) ) failures.Add( "Long text field was silently truncated." );
		field.Field = "multiline";
		field.Text += "\n" + new string( 'y', 1022 );
		if ( !SBWorkbenchRules.Valid( field ) ) failures.Add( "Multiline field could not hold a complete draft." );
		field.Text += "x";
		if ( SBWorkbenchRules.Valid( field ) ) failures.Add( "Accepted more than 2048 multiline characters." );
		var literal = new string( 'x', 4096 );
		var document = new string( 'y', SBDesign.PortableMaximum );
		if ( !SBWorkbenchRules.Transfer( literal, false ) || SBWorkbenchRules.Transfer( literal + "x", false )
			|| !SBWorkbenchRules.Transfer( document, true ) || SBWorkbenchRules.Transfer( document + "x", true ) || SBWorkbenchRules.Transfer( "x\0x", true ) ) failures.Add( "Import/export crossed the literal or document text boundary." );
	}

	public static List<string> Run()
	{
		var failures = Example();
		Permissions( failures );
		Slices( failures );
		Limits( failures );
		Fields( failures );
		return failures;
	}
}
