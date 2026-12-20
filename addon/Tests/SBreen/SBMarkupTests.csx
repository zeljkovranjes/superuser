public static class SBMarkupTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Roster( failures );
		SlotOwnership( failures );
		Page( failures );
		Unsafe( failures );
		Limits( failures );
		Diagnostics( failures );
		return failures;
	}

	static void Roster( List<string> failures )
	{
		const string html = "<main><header>{{title}} · {{ count }}/{{max}}</header><slot name='search'/><slot name='columns'/>"
			+ "<rows><div class='line'><slot name='avatar'/><section class='wide'><slot name='prefix'/><strong>{{name}}</strong>"
			+ "<small>{{rank}} &amp; {{team}}</small></section><span class='score bright'>{{kills}} / {{deaths}} · {{ping}}ms</span>"
			+ "<slot name='cells'/><slot name='actions'></slot></div></rows><footer>{{server}} · {{map}}</footer></main>";
		const string css = "main { background: linear-gradient(to right, #191a1e, #22242a); padding: 8px 12px; border: 1px solid #303239; }"
			+ ".line { min-height: 40px; gap: 8px; box-shadow: 0 2px 6px #00000080; } .wide { flex-grow: 1; flex-basis: 0; }"
			+ ".score { color: #ffffff; width: 20%; } .bright { color: #79d9cc; } span, footer { color: #a9adb6; font-family: 'Roboto Mono'; }";
		var layout = SBMarkup.Parse( html, css, SBScoreboardLayout.Schema() );
		if ( layout.Error != "" ) { failures.Add( "Rejected a supported custom roster: " + layout.Error ); return; }
		var server = new Dictionary<string, string> { { "title", "Arcade" }, { "count", "29" }, { "max", "32" }, { "server", "North" }, { "map", "City" } };
		if ( layout.Root.Children[0].Children[0].Expand( key => server[key] ) != "Arcade · 29/32"
			|| layout.Root.Children[4].Children[0].Expand( key => server[key] ) != "North · City" ) failures.Add( "Host bindings did not stay in the header and footer." );
		var row = layout.Row.Children;
		if ( row[0].Slot != "avatar" || row[1].Children[0].Slot != "prefix" || row[3].Slot != "cells" || row[4].Slot != "actions" )
			failures.Add( "Lost or reordered nested host controls." );
		var name = row[1].Children[1];
		const string attack = "</strong><slot name='actions'/>{{team}}";
		if ( name.Expand( key => attack + "\n\u202e" ) != attack || name.Expand( key => "Sam" ) != "Sam" )
			failures.Add( "Player data was reinterpreted as a template, leaked across players, or retained hidden controls." );
		var player = new Dictionary<string, string> { { "rank", "Guide" }, { "team", "Red" }, { "kills", "9" }, { "deaths", "4" }, { "ping", "16" } };
		if ( row[1].Children[2].Expand( key => player[key] ) != "Guide & Red" || row[2].Expand( key => player[key] ) != "9 / 4 · 16ms" )
			failures.Add( "Joined literals, entities and row fields incorrectly." );
		if ( row[2].Style["color"] != "#79d9cc" || row[2].Style["font-family"] != "Roboto Mono" || layout.Root.Children[4].Style["color"] != "#a9adb6" )
			failures.Add( "Class priority or CSS source order crossed element boundaries." );
	}

	static void SlotOwnership( List<string> failures )
	{
		var schema = new SBMarkupSchema( "", "columns", "points", "columns,action" ) { ExclusiveRowSlot = "columns" };
		const string start = "<main><slot name='columns'/><rows><div>{{points}}";
		const string end = "</div></rows></main>";
		const string columns = "<slot name='columns'/>";
		const string action = "<slot name='action'/>";
		if ( SBMarkup.Parse( start + columns + end, "", schema ).Error != "" ) failures.Add( "A host slot or text blocked a composite row control." );
		foreach ( var body in new[] { action + columns, columns + "<div>" + action + "</div>" } )
		{
			var result = SBMarkup.Parse( start + body + end, "", schema );
			if ( result.Root is not null || result.ErrorOffset != start.Length + body.LastIndexOf( "name='" ) + 6 )
				failures.Add( "Did not identify the second of two conflicting row controls." );
		}
	}

	static void Page( List<string> failures )
	{
		const string start = "module \"cards\" {} ui.page(\"Updates\");ui.markup(\"";
		const string end = "\");ui.end();";
		foreach ( var body in new[] { "<script>run()</script>", "<slot name='actions'/>", "<div>X</div>\",\"div { cursor: none; }" } )
		{
			var result = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", start + body + end } } );
			if ( result.Program is not null ) failures.Add( "A page could publish unsafe markup: " + body );
		}
		var cards = SBCompiler.Compile( start + "<article><h1>Update</h1><p>Use &lt;Tab&gt;</p></article>\",\"article { gap: 4px; }" + end );
		var wire = SBViewWire.Tree( cards, new Dictionary<string, string>() )[0].Children[0];
		var template = SBMarkup.Parse( wire.Arg( "html", 0, "" ), wire.Arg( "css", 1, "" ), SBMarkupSchema.Empty() );
		if ( template.Error != "" || template.Root.Children[1].Literal != "Use <Tab>" || template.Root.Style["gap"] != "4px" )
			failures.Add( "A static module's template or scoped style was lost in transport." );
	}

	static void Rejected( List<string> failures, string html, string css, SBMarkupSchema schema, string source )
	{
		var result = SBMarkup.Parse( html, css, schema );
		if ( result.Root is not null || result.Row is not null || result.Error == "" || result.ErrorOffset < 0 || result.ErrorSource != source )
			failures.Add( "Unsafe or broken template exposed a render tree or lost its diagnostic: " + (source == "HTML" ? html : css) );
	}

	static void Unsafe( List<string> failures )
	{
		var empty = SBMarkupSchema.Empty();
		foreach ( var html in new[] { "<script>run()</script>", "<img src='https://remote/'>", "<a href='file:///x'>X</a>", "<div onclick='ban()'></div>",
			"<div style='position:fixed'></div>", "<div class='a' class='b'></div>", "<div class='{{name}}'></div>", "<div>{{settings.key}}</div>",
			"<div><slot name='actions'/></div>", "<main><rows><div></div></rows></main>", "<span>broken</label>", "<div></div><footer></footer>" } )
			Rejected( failures, html, "", empty, "HTML" );
		var board = SBScoreboardLayout.Schema();
		const string list = "<rows><div>{{name}}</div></rows>";
		foreach ( var body in new[] { "<header>Missing rows</header>", list + list, "<rows><div></div><div></div></rows>", "<rows><div>" + list + "</div></rows>",
			"{{name}}" + list, "<slot name='avatar'/>" + list, "<rows><div>{{server}}</div></rows>", "<rows><div>{{{name}}}</div></rows>",
			"<rows><div><slot name='kick'/></div></rows>", "<rows><div><slot name='actions' command='ban'/></div></rows>",
			"<rows><div><slot name='actions'/><slot name='actions'/></div></rows>", "<rows><div><slot name='avatar'>text</slot></div></rows>" } )
			Rejected( failures, "<main>" + body + "</main>", "", board, "HTML" );
		foreach ( var rule in new[] { "position: absolute", "z-index: 1", "cursor: none", "pointer-events: all", "overflow: visible", "display: none", "opacity: 0",
			"transform: translateX(-10px)", "margin: -1px", "width: 101%", "height: 9999999px", "width: NaNpx", "width: calc(100% + 1px)", "width: {{count}}px",
			"font-family: url(http://remote)", "background: url(https://remote)", "background: linear-gradient(to right, #000000, url(x))",
			"background-image: url(file:///x)", "background: u\\72l(x)", "color: var(--other)", "color: #abcdef!important", "gap: 2px; pointer-events: auto" } )
			Rejected( failures, "<main>" + list + "</main>", ".unused {" + rule + "}", board, "CSS" );
		foreach ( var css in new[] { "@import 'http://remote';", "* {color:#abcdef}", ".card .menu {color:#abcdef}", ":root {}", ".card:hover {}", "div { color: #abcdef;" } )
			Rejected( failures, "<div class='card'></div>", css, empty, "CSS" );
	}

	static void Limits( List<string> failures )
	{
		var empty = SBMarkupSchema.Empty();
		var nested = "<span>A</span>";
		var wide = "";
		for ( int i = 0; i < 10; i++ ) nested = "<div>" + nested + "</div>";
		for ( int i = 0; i < 32; i++ ) wide += "<span>{{name}}</span>";
		Rejected( failures, nested, "", empty, "HTML" );
		Rejected( failures, "<div><rows><div>" + wide + "</div></rows></div>", "", SBScoreboardLayout.Schema(), "HTML" );
		Rejected( failures, "<span>OK</span>" + new string( ' ', SBMarkup.MaxHtml ), "", empty, "HTML" );
		Rejected( failures, "<span>OK</span>", new string( ' ', SBMarkup.MaxCss + 1 ), empty, "CSS" );
	}

	static void Diagnostics( List<string> failures )
	{
		const string html = "<div>\r\n  <span>{{secret}}</span></div>";
		var error = SBMarkup.Parse( html, "", SBMarkupSchema.Empty() );
		if ( error.ErrorOffset != html.IndexOf( "secret" ) || !error.Error.StartsWith( "HTML 2:11:" ) ) failures.Add( "HTML diagnostic missed the first unknown binding." );
		const string css = ".tag {\n  pointer-events: all;\n}";
		error = SBMarkup.Parse( "<div></div>", css, SBMarkupSchema.Empty() );
		if ( error.ErrorOffset != css.IndexOf( "pointer-events" ) || !error.Error.StartsWith( "CSS 2:3:" ) ) failures.Add( "CSS diagnostic missed the forbidden property." );
		const string raw = ".tag {\n  gap: -8px;\n}";
		error = SBMarkup.Parse( "<div></div>", raw, SBMarkupSchema.Empty() );
		if ( error.ErrorOffset != raw.IndexOf( "-8px" ) || !error.Error.StartsWith( "CSS 2:8:" ) ) failures.Add( "CSS diagnostic missed the invalid value." );
	}
}
