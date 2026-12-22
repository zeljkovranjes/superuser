public sealed class SBGuiTemplateTests : SBHost
{
	// One test covers many separate frames of a whole 32-person field.
	public const int Budget = 100000000;
	public SBPublicCell Points = new SBPublicCell();
	public SBPublicCell Fuel = new SBPublicCell();
	public SBPublicCell Divisions = new SBPublicCell();
	public SBPublicCell Team = new SBPublicCell();
	public SBPublicCell Rank = new SBPublicCell();
	public int Reads;
	public override SBPublicCell Cell( string steamId, string key )
	{
		Reads++;
		if ( key == "race:points" ) return Points;
		if ( key == "race:fuel" ) return Fuel;
		if ( key == "roles" ) return Divisions;
		if ( key == "race:ink" ) return Rank;
		return Team;
	}

	static SBProgram Race() => SBCompiler.Compile( "module \"race\" {} gui.surface(\"car\", layer:\"nameplate\") "
		+ "on(\"gui.open\")(s){gui.template(\"car\") gui.schema(\"title:text:32=Qualifying\") gui.preset(\"Open\",\"{}\") gui.preset(\"Final\",\"{\\\"title\\\":\\\"Finals\\\"}\") } "
		+ "on(\"gui.render\")(s){gui.route(\"roles\",\"vip\",\"Final\",2,true) gui.route(\"team\",\"crew\",\"Open\",3) "
		+ "gui.follow(\"right\",far:440) gui.line(1,0,21,0,2,\"#cceeff\",\"lead\") gui.flip(\"right\",120) "
		+ "gui.text(gui.read(\"title\"),\"\",\"caption\") gui.text(\"{value}\",\"\",\"total\") gui.bind(\"race:points\",missing:\"?\") "
		+ "for i in 0..3 { if i==1 {continue} if i==2 {gui.ring(0,\"\",\"fuel\") gui.bind(\"race:fuel\",maximum:20) gui.tint(\"race:fuel\",\"#ff0000\",\"#00ff00\",20)} } "
		+ "gui.box(\"\",\"pit\") gui.showIf(\"race:fuel\",\"below\",5) gui.text(\"Pit stop\") gui.end() }" );

	static SBGuiRun Mount( SBProgram program, SBGuiTemplates cache, SBDesignSession session, SBGuiTemplateTests reader, int id )
	{
		return new SBGuiRun( program, program.Gui.Surfaces["car"], new SBGuiState(), reader )
		{
			Subject = id.ToString(), Templates = cache, Designs = session,
			Projected = new SBFollowProjection { X = 400, Width = 1920, Scale = 1, Available = true }
		};
	}

	// A slice may stop between any two statements, including in a for loop. Never rely on the speed of the machine.
	static void Drain( SBGuiRun run, int frame )
	{
		for ( int i = 0; i < 256 && run.Pending; i++ ) run.Render( frame + i );
		if ( run.Pending ) throw new Exception( "Template construction did not finish." );
	}

	public static List<string> Batch()
	{
		var failures = new List<string>();
		var program = Race();
		var session = new SBDesignSession( program.Gui.Designs );
		var cache = new SBGuiTemplates( program, session );
		var direct = new SBGuiRun( program, program.Gui.Surfaces["car"], new SBGuiState(), new SBGuiTemplateTests() );
		direct.Fire( "gui.open", SBDataValue.Text( "car" ) );
		if ( !cache.Has( "car" ) ) failures.Add( "An opted-in display was not collected for sharing." );
		var readers = new List<SBGuiTemplateTests>();
		var mounts = new List<SBGuiRun>();
		var work = 0;
		var reads = 0;
		for ( int i = 0; i < 32; i++ )
		{
			var reader = new SBGuiTemplateTests();
			reader.Points.Set( "-1" );
			reader.Fuel.Set( "0" );
			readers.Add( reader );
			var mount = Mount( program, cache, session, reader, i );
			mounts.Add( mount );
			Drain( mount, 0 );
			work += mount.TotalSteps;
			reads += reader.Reads;
		}
		for ( int frame = 1; frame <= 8; frame++ )
		{
			for ( int i = 0; i < 32; i++ )
			{
				var run = mounts[i];
				readers[i].Points.Set( (frame * 32 + i).ToString() );
				readers[i].Fuel.Set( frame.ToString() );
				run.State.Revision++;
				run.Projected.X = frame == 8 ? 1900 : 200 + frame;
				if ( !run.Render( frame + 300 ) || !run.Tree.Partial ) throw new Exception( "Value packet did not reach a retained tree." );
				var nodes = run.Tree.Nodes;
				if ( nodes["total"].Text != readers[i].Points.Text || nodes["fuel"].Value != frame / 20.0 || nodes["pit"].Hidden != (frame >= 5) ) throw new Exception( "Subject or threshold crossed into another row." );
				if ( frame == 8 && nodes["lead"].Inline["left"] != "-21px" ) throw new Exception( "Mirroring did not follow the projection." );
			}
		}
		foreach ( var mount in mounts ) work -= mount.TotalSteps;
		foreach ( var reader in readers ) reads -= reader.Reads;
		if ( cache.Builds != 1 || work != 0 || reads != 0 ) failures.Add( "Changing public values re-entered the VM or ran string-key lookups." );
		return failures;
	}

	public static List<string> Routing()
	{
		var failures = new List<string>();
		var program = Race();
		var session = new SBDesignSession( program.Gui.Designs );
		var cache = new SBGuiTemplates( program, session );
		var reader = new SBGuiTemplateTests();
		reader.Divisions.Set( "vip2,staff,vip" );
		var run = Mount( program, cache, session, reader, 1 );
		Drain( run, 1 );
		if ( run.Tree.Nodes["caption"].Text != "Finals" || !run.Tree.Nodes["fuel"].Missing || !run.Tree.Nodes["pit"].Hidden ) failures.Add( "Inherited assignment or missing meter failed." );
		reader.Team.Set( "crew" );
		run.State.Revision++;
		Drain( run, 301 );
		if ( run.Tree.Nodes["caption"].Text != "Qualifying" ) failures.Add( "Explicit assignment did not win." );
		reader.Points.Set( "0" );
		reader.Fuel.Set( "20" );
		run.State.Revision++;
		Drain( run, 601 );
		if ( run.Tree.Nodes["total"].Text != "0" || run.Tree.Nodes["fuel"].Tint != SuperuserPrefixColor.ParseHex( "#00ff00" ) ) failures.Add( "Zero disappeared or the high tint was lost." );
		reader.Points.Clear();
		reader.Divisions.Set( "vip2" );
		reader.Team.Clear();
		run.Revoke();
		Drain( run, 901 );
		if ( run.Tree.Nodes["total"].Text != "?" || run.Tree.Nodes["caption"].Text != "Qualifying" || cache.Builds != 2 ) failures.Add( "Withdrawn data survived a rebind or a partial role name matched." );
		return failures;
	}

	public static List<string> Validation()
	{
		var failures = new List<string>();
		var baseCode = "module \"laps\" {} settings { enabled:bool=true pace:int=3 } gui.surface(\"live\",layer:\"hud\") gui.surface(\"edit\",layer:\"panel\") ";
		var use = "on(\"gui.open\")(s){gui.template((\"live\"));gui.gate((\"live\"),(\"enabled\"));} ";
		foreach ( var statement in new List<string> { "gui.button(\"go\",\"Go\")", "gui.text(gui.get(\"key\"))", "gui.text(gui.value(\"name\"))", "gui.text(gui.title(\"role\",\"pit\"))" } )
		{
			var rejected = false;
			try { SBCompiler.Compile( baseCode + use + "on(\"gui.render\")(s){if s==\"live\" {" + statement + "}}" ); }
			catch ( Exception error ) { rejected = error.Message.Contains( "display template" ); }
			if ( !rejected ) failures.Add( "Unsafe template operation not diagnosed: " + statement );
		}
		foreach ( var pair in new List<string> { "\"typo\",\"enabled\"", "\"live\",\"pace\"", "\"live\",\"typo\"" } )
		{
			var rejected = false;
			try { SBCompiler.Compile( baseCode + "on(\"gui.open\")(s){gui.gate(" + pair + ")}" ); }
			catch ( Exception error ) { rejected = error.Message.Contains( "gui.gate" ); }
			if ( !rejected ) failures.Add( "Missing or non-boolean gate: " + pair );
		}
		var valid = SBCompiler.Compile( baseCode + use + "on(\"gui.render\")(s){let editing=s==\"edit\" if editing {gui.button(\"save\",\"Save\")}else{gui.text(\"Fastest lap\")}}" );
		var editor = SBCompiler.Compile( SBGuiSource.Filter( valid, 2 ) );
		if ( editor.Gui.Surfaces.ContainsKey( "live" ) || editor.Gui.Gates is not null || editor.Gui.Templates is not null ) failures.Add( "A disabled surface leaked into the editor projection." );
		foreach ( var css in new List<string> { "line-height:20px", "text-stroke:1px #112233" } )
			if ( SBCompiler.Compile( "module \"ink\" {} gui.style(\"lap\",\"" + css + "\")" ).MinSuperuser != "0.1.19" ) failures.Add( "Missing install floor: " + css );
		if ( SBCompiler.Compile( "module \"ink\" {} gui.style(\"lap\",\"font-size:16px\")" ).MinSuperuser == "0.1.19" ) failures.Add( "Older style needlessly requires the new host." );
		return failures;
	}

	public static List<string> Failure()
	{
		var failures = new List<string>();
		var program = SBCompiler.Compile( "module \"qualifying\" {} gui.surface(\"car\",layer:\"nameplate\") gui.surface(\"edit\",layer:\"panel\") "
			+ "on(\"gui.open\")(s){gui.template(\"car\") gui.schema(\"size:int:0:20=14\") gui.preset(\"Open\",\"{}\") gui.preset(\"Bad\",\"{\\\"size\\\":\\\"1\\\"}\") } "
			+ "on(\"gui.render\")(s){if s==\"edit\" {gui.button(\"fix\",\"Change font\") return} gui.route(\"team\",\"crew\",\"Bad\") gui.text(\"Lap\",\"\",\"score\") gui.css(\"font-size:{size}px\")}" );
		var session = new SBDesignSession( program.Gui.Designs );
		var cache = new SBGuiTemplates( program, session );
		var reader = new SBGuiTemplateTests();
		reader.Team.Set( "crew" );
		var first = Mount( program, cache, session, reader, 1 );
		Drain( first, 0 );
		var second = Mount( program, cache, session, reader, 2 );
		Drain( second, 400 );
		if ( first.Tree.Nodes["score"].Inline["font-size"] != "14px" || second.TotalSteps != 0 ) failures.Add( "The invalid linked design was retried or did not fall back." );
		program.Gui.Designs.First = "Bad";
		session = new SBDesignSession( program.Gui.Designs );
		cache = new SBGuiTemplates( program, session );
		var rejected = false;
		try { Drain( Mount( program, cache, session, reader, 1 ), 800 ); }
		catch ( Exception error ) { rejected = error.Message.Contains( "font-size" ); }
		var edit = new SBGuiRun( program, program.Gui.Surfaces["edit"], new SBGuiState(), reader );
		edit.Render( 1 );
		if ( !rejected || !edit.Tree.Nodes.ContainsKey( "fix" ) ) failures.Add( "A broken default stopped the interactive surface or went undiagnosed." );
		var controls = SBCompiler.Compile( "module \"paint\" {} gui.surface(\"edit\",layer:\"panel\") on(\"gui.open\")(s){gui.schema(\"size:int:0:20=1\")} "
			+ "on(\"gui.render\")(s){gui.region(\"frame\") gui.region(\"inspector\") gui.field(\"size\",\"number\",\"Size\",gui.number(\"size\"),min:0,max:20) gui.end() "
			+ "gui.region(\"canvas\",\"Sample\",\"preview\") gui.text(\"Sample\",\"\",\"item\") gui.css(\"font-size:{size}px\") gui.end() gui.end()}" );
		var workbench = new SBGuiRun( controls, controls.Gui.Surfaces["edit"], new SBGuiState(), null ) { Workbench = true, Designs = new SBDesignSession( controls.Gui.Designs ) };
		workbench.Render( 1 );
		if ( workbench.Closed || !workbench.Tree.Nodes.ContainsKey( "size" ) || workbench.Tree.Nodes.ContainsKey( "item" ) || !workbench.Tree.Nodes["preview"].Hint.Contains( "font-size" ) ) failures.Add( "Bad preview discarded the controls needed to fix it." );
		workbench.Designs.Begin();
		workbench.Designs.Edit( "set", "size", "16" );
		workbench.Render( 2 );
		if ( workbench.Tree.Nodes["item"].Inline["font-size"] != "16px" ) failures.Add( "A repaired preview stayed hidden." );
		return failures;
	}

	public static List<string> Conditions()
	{
		var failures = new List<string>();
		var program = SBCompiler.Compile( "module \"laps\" {} gui.surface(\"car\",layer:\"nameplate\") on(\"gui.open\")(s){gui.template(\"car\")} "
			+ "on(\"gui.render\")(s){gui.text(\"{name}\",\"\",\"title\") gui.bind(\"name\",format:\"percent\") gui.css(\"left:50px;top:6px;width:30px;justify-content:flex-start\") "
			+ "gui.flip(\"left\",90,inside:true) gui.shift(\"race:fuel\",-10,down:-4,grow:10) gui.showIf(\"roles\",\"contains\",\"pit\") "
			+ "gui.box(\"\",\"strip\") gui.css(\"left:0px;flex-direction:row;justify-content:flex-start\") gui.flip(\"left\",90,inside:true) "
			+ "gui.styled(\"\",\"\",\"owner\") gui.bind(\"styledLabel\",rank:\"race:ink\") gui.end() "
			+ "gui.ring(0,\"\",\"ring\") gui.bind(\"race:fuel\",missing:\"\") gui.showIf(\"race:fuel\",\"belowKey\",\"race:points\")}" );
		var reader = new SBGuiTemplateTests();
		reader.Team.Set( "007" );
		reader.Rank.Set( "#134b2a" );
		reader.Divisions.Set( "pitcrew,pit" );
		reader.Points.Set( "80" );
		var run = Mount( program, new SBGuiTemplates( program, null ), null, reader, 1 );
		Drain( run, 0 );
		var title = run.Tree.Nodes["title"];
		var strip = run.Tree.Nodes["strip"];
		if ( strip.Inline["flex-direction"] != "row-reverse" || strip.Inline["justify-content"] != "flex-start" || title.Inline["top"] != "2px" || title.Inline["width"] != "40px" ) failures.Add( "Reversing a row changed its leading edge or reserved space for a missing badge." );
		var owner = run.Tree.Nodes["owner"];
		if ( owner.RankInk != "#134b2a" || owner.Hint != "" || !owner.Combined ) failures.Add( "Explicit rank color was confused with base label color." );
		var ring = run.Tree.Nodes["ring"];
		if ( title.Text != "007" || title.Hidden || title.Inline["right"] != "40px" || !ring.Hidden ) failures.Add( "A name was formatted, an exact group missed or absent data exposed." );
		reader.Rank.Set( "#354017" );
		reader.Fuel.Set( "60" );
		reader.Divisions.Set( "pitcrew" );
		run.State.Revision++;
		run.Projected.X = 10;
		Drain( run, 300 );
		if ( owner.RankInk != "#354017" || title.Inline["top"] != "6px" || title.Inline["width"] != "30px" || strip.Inline["flex-direction"] != "row" ) failures.Add( "A rank change or restored data left stale colors or dimensions." );
		if ( !title.Hidden || title.Inline["left"] != "50px" || ring.Hidden || ring.Value != 0.6 ) failures.Add( "A partial role matched, contents failed to mirror or data failed to appear." );
		reader.Points.Set( "60" );
		run.State.Revision++;
		Drain( run, 600 );
		if ( !ring.Hidden ) failures.Add( "A comparison did not refresh after only the limit changed." );
		return failures;
	}

	public static List<string> Run()
	{
		var failures = Batch();
		failures.AddRange( Routing() );
		failures.AddRange( Validation() );
		failures.AddRange( Failure() );
		failures.AddRange( Conditions() );
		return failures;
	}
}
