/// <summary>Loops, local functions and compatible version pins, run from source through the compiler and the VM.</summary>
public static class SBFlowTests
{
	static string Output( string body )
	{
		var host = new SBLanguageHost();
		var program = SBCompiler.Compile( "module \"flow\" {} on(\"start\")() { " + body + " }" );
		SBVm.Run( program.Events[0], new Dictionary<string, SBValue>(), host );
		return string.Join( ",", host.Lines );
	}

	static void Same( List<string> failures, string label, string body, string expected )
	{
		try
		{
			var actual = Output( body );
			if ( actual != expected ) failures.Add( label + ": expected " + expected + " but got " + actual );
		}
		catch ( Exception e ) { failures.Add( label + ": " + e.Message ); }
	}

	static void Fails( List<string> failures, string label, string body, string part )
	{
		try { failures.Add( label + ": accepted, printed " + Output( body ) ); }
		catch ( Exception e )
		{
			if ( e.Message.IndexOf( part, StringComparison.OrdinalIgnoreCase ) < 0 ) failures.Add( label + ": wrong error: " + e.Message );
		}
	}

	static void Loops( List<string> failures )
	{
		Same( failures, "exclusive range", "for i in 0..3 { print(i); }", "0,1,2" );
		Same( failures, "empty range", "for i in 3..3 { print(i); } print(\"end\");", "end" );
		Same( failures, "descending range runs no pass", "for i in 3..0 { print(i); } print(\"end\");", "end" );
		Same( failures, "end read once", "let n = 2; for i in 0..n { n = 9; print(i); }", "0,1" );
		Same( failures, "break", "for i in 0..9 { if i == 2 { break; } print(i); } print(\"after\");", "0,1,after" );
		Same( failures, "continue", "for i in 0..4 { if i == 1 { continue; } print(i); }", "0,2,3" );
		Same( failures, "break leaves only the inner loop", "for i in 0..2 { for k in 0..5 { if k == 1 { break; } print(i * 10 + k); } }", "0,10" );
		Same( failures, "return leaves every loop", "for i in 0..3 { for k in 0..3 { if k == 1 { return; } print(k); } } print(\"never\");", "0" );
		Same( failures, "while with break", "let i = 0; while true { i = i + 1; if i > 3 { break; } print(i); }", "1,2,3" );
		Same( failures, "while with continue", "let i = 0; while i < 4 { i = i + 1; if i == 2 { continue; } print(i); }", "1,3,4" );
		Same( failures, "a local inside a stopped pass is released", "for i in 0..3 { let x = i; if x == 1 { continue; } print(x); } let x = 7; print(x);", "0,2,7" );
		Fails( failures, "endless loop", "while true { continue; }", "budget" );
		Fails( failures, "huge range", "for i in 0..100000000 { }", "budget" );
	}

	static void Functions( List<string> failures )
	{
		Same( failures, "call", "fn twice(x:int):int { return x * 2; } print(twice(4));", "8" );
		Same( failures, "nested calls", "fn add(a:int, b:int):int { return a + b; } print(add(add(1, 2), add(3, 4)));", "10" );
		Same( failures, "own names", "fn f(x:int):int { let y = x + 1; return y; } let y = 5; print(f(1)); print(y);", "2,5" );
		Same( failures, "return from a loop in a function", "fn first(n:int):int { for i in 0..n { if i * i > 10 { return i; } } return 0 - 1; } print(first(9)); print(\"on\");", "4,on" );
		Fails( failures, "missing return", "fn f(x:int):int { let y = x; } print(f(1));", "return" );
		Fails( failures, "recursion", "fn f(x:int):int { return f(x); } print(f(1));", "" );
		Fails( failures, "effects in a function", "fn f(x:int):int { print(x); return x; } print(f(1));", "" );
	}

	static string Repeat( string text, int count )
	{
		var made = "";
		for ( var i = 0; i < count; i++ ) made += text;
		return made;
	}

	// Breen's own call limit cannot be caught, so the deepest legal program must stop with an ordinary error first.
	static void Depth( List<string> failures )
	{
		var loops = "";
		for ( var i = 0; i < 9; i++ ) loops += "for a" + i + " in 0..1 { ";
		var ends = Repeat( "} ", 9 );
		var deep = "fn f(x:string):string { let r=\"\"; " + loops + "r = " + Repeat( "text.upper( ", 20 ) + "x" + Repeat( " )", 20 ) + "; " + ends + "return r; } "
			+ "let r=\"\"; " + loops + "r = " + Repeat( "text.upper( ", 20 ) + "f(\"a\")" + Repeat( " )", 20 ) + "; " + ends + "print(r);";
		Fails( failures, "deep loops, calls and functions", deep, "deep" );
		// What 0.1.16 allowed keeps working: eleven nested ifs around a deep expression.
		Same( failures, "deep code from earlier modules", Repeat( "if true { ", 11 ) + "print(" + Repeat( "text.upper( ", 20 ) + "\"a\"" + Repeat( " )", 20 ) + "); " + Repeat( "} ", 11 ), "A" );
		Same( failures, "nested arguments are not nested calls", "fn add(a:int, b:int):int { return a + b; } print(" + Repeat( "add( ", 10 ) + "1" + Repeat( ", 1 )", 10 ) + ");", "11" );
	}

	static SBVm Measure( string body, int seed, int steps )
	{
		var program = SBCompiler.Compile( "module \"flow\" {} on(\"start\")() { " + body + " }" );
		var vm = new SBVm();
		vm.Seed = seed;
		vm.Limit( steps );
		vm.Execute( program.Events[0], new Dictionary<string, SBValue>(), new SBLanguageHost() );
		return vm;
	}

	static string Refusal( string body, int seed, int steps )
	{
		try { Measure( body, seed, steps ); return ""; }
		catch ( Exception e ) { return e.Message; }
	}

	static void Limits( List<string> failures )
	{
		// Eleven nested while loops around a deep expression compiled and ran in 0.1.16.
		var deep = "let n = 0; ";
		for ( var i = 1; i <= 11; i++ ) deep += "while n < " + i + " { n = " + i + "; ";
		deep += "print(" + Repeat( "text.upper( ", 20 ) + "\"a\"" + Repeat( " )", 20 ) + "); " + Repeat( "} ", 11 );
		Same( failures, "deepest while nesting from earlier modules", deep, "A" );
		if ( !Refusal( deep, 40, SBVm.MaximumSteps ).Contains( "nests too deeply" ) ) failures.Add( "Calls open in the waiting module were not counted." );
		if ( Refusal( "print(\"a\");", 40, SBVm.MaximumSteps ) != "" ) failures.Add( "A shallow handler was refused inside another module's call." );
		if ( !Refusal( "for i in 0..200 { }", 0, 100 ).Contains( "budget" ) ) failures.Add( "A reduced step allowance was ignored." );
		if ( Refusal( "for i in 0..20 { }", 0, 100 ) != "" ) failures.Add( "A reduced step allowance refused work inside it." );
		var empty = Measure( "for i in 0..0 { }", 0, SBVm.MaximumSteps ).Allocated;
		if ( Measure( "for i in 0..10 { }", 0, SBVm.MaximumSteps ).Allocated - empty != 180 ) failures.Add( "Loop indexes are not charged." );
		var call = "fn f(x:int):int { return 1; } let y = 1; ";
		if ( Measure( call + "y = f(1);", 0, SBVm.MaximumSteps ).Allocated - Measure( call + "y = 1;", 0, SBVm.MaximumSteps ).Allocated < 80 )
			failures.Add( "Local function frames are not charged." );
	}

	static void Pins( List<string> failures )
	{
		var cases = new List<string>
		{
			"1.0.0|1.0.0|yes", "1.0.0|1.0.1|no", "1.0.1+|1.0.1|yes", "1.0.1+|1.0.0|no", "1.0.1+|1.4.0|yes", "1.0.1+|2.0.0|no",
			"1.0.9+|1.0.10|yes", "0.1.0+|0.2.0|yes", "1.0.0+|1.0|no", "1.0+|1.0.0|no", "+|1.0.0|no",
		};
		foreach ( var entry in cases )
		{
			var parts = entry.Split( '|' );
			if ( SBHooks.Satisfies( parts[0], parts[1] ) != (parts[2] == "yes") ) failures.Add( "Version pin: " + entry );
		}
		if ( !SBExportsCatalog.Trusts( "other@2.0.0, safe@1.0.0+", "safe@1.4.2" ) || !SBExportsCatalog.Trusts( "safe@1.0.0", "safe@1.0.0" )
			|| SBExportsCatalog.Trusts( "safe@1.0.0", "safe@1.0.1" ) || SBExportsCatalog.Trusts( "safe@1.0.0+", "safe@2.0.0" )
			|| SBExportsCatalog.Trusts( "safe@1.0.0+", "unsafe@1.0.0" ) || SBExportsCatalog.Trusts( "", "" ) || SBExportsCatalog.Trusts( "safe", "safe@1.0.0" )
			|| SBExportsCatalog.Trusts( "safe@1.0.0+", "" ) ) failures.Add( "A trusted module list matched the wrong sender." );
		var listener = SBCompiler.Compile( "module \"reader\" {} on(\"join\")(p) { print(hooks.read(\"safe@1.2.0+/value\")); }" );
		var provider = SBCompiler.Compile( "module \"safe\" {version:\"1.3.4\"} on(\"join\")(p) { hooks.emit(\"value\",\"hi\"); }" );
		if ( SBHooks.Problem( listener, "safe", provider ) != "" ) failures.Add( "A newer compatible provider was refused: " + SBHooks.Problem( listener, "safe", provider ) );
		if ( SBHooks.Listener( listener, provider, "value" ) != "hook:safe@1.2.0+/value" ) failures.Add( "The listener's own pin must name its event." );
		provider.Version = "2.0.0";
		if ( SBHooks.Problem( listener, "safe", provider ) == "" || SBHooks.Listener( listener, provider, "value" ) is not null ) failures.Add( "A new major version was accepted." );
	}

	static void Calls( List<string> failures )
	{
		var caller = SBCompiler.Compile( "module \"shop\" {} on(\"join\")(p) { print(exports.call(\"bank@1.0.0+/balance\", p.id)); }" );
		if ( !caller.Hooks.Contains( "bank@1.0.0+/balance" ) || caller.Requires != "bank" ) failures.Add( "A module call must declare its provider." );
		if ( caller.MinSuperuser != SBProgram.Platform ) failures.Add( "A module call needs the runtime that added it." );
		var provider = SBCompiler.Compile( "module \"bank\" {} on(\"exports.request\")(sender, topic, data) { exports.answer(\"balance\", \"12\"); }" );
		if ( !provider.Exports.Contains( "balance" ) || SBHooks.Problem( caller, "bank", provider ) != "" ) failures.Add( "The offered topic was not exported." );
		Fails( failures, "answer outside a request", "exports.answer(\"balance\", \"1\");", "" );
		Fails( failures, "computed reference", "let r = \"bank@1.0.0/x\"; print(exports.call(r, \"\"));", "literal" );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		Loops( failures );
		Functions( failures );
		Depth( failures );
		Limits( failures );
		Pins( failures );
		Calls( failures );
		return failures;
	}
}
