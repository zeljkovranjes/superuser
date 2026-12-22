/// <summary>Each denial leaves the other checks satisfied so one missing guard is observable.</summary>
public sealed class SBGuiSafetyTests : SBHost
{
	const string Head = "module \"reviewprobe\" {} gui.surface(\"main\",layer:\"hud\") ";
	const string Id = "76561198000000001";

	static SBGuiRun Open( string body )
	{
		var program = SBCompiler.Compile( Head + body );
		return new SBGuiRun( program, program.Gui.Surfaces["main"], new SBGuiState(), null );
	}

	string _completed = "";

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( name != "print" ) throw new Exception( "Unexpected event action." );
		_completed += args[0].Text;
		return null;
	}

	int Deliver( SBProgram program, string value )
	{
		var name = program.Events[0].Name;
		var shared = SBEventBudget.Begin( name );
		var steps = 0;
		foreach ( var handler in program.Events )
		{
			var args = new Dictionary<string, SBValue> { { "who", new SBValue( "player", Id ) }, { "topic", SBDataValue.Text( "event" ) }, { "payload", SBDataValue.Text( value ) } };
			if ( name == "hooks.request" ) args.Add( "sender", SBDataValue.Text( "sender@1.0.0" ) );
			var vm = SBEventBudget.Handler( shared );
			var before = vm.Used;
			vm.Execute( handler, args, this );
			steps += vm.Used - before;
		}
		return SBEventBudget.Cost( 0, steps );
	}

	static void Legacy( List<string> failures )
	{
		var host = new SBGuiSafetyTests();
		var body = "{let i=0 while i<600 {i=i+1} print(payload)} ";
		var hook = "on(\"hooks.request\")(sender,who,topic,payload)" + body;
		var old = SBCompiler.Compile( Head + hook + hook );
		var queue = new List<string> { "A", "B", "C", "D" };
		var ticks = 0;
		while ( queue.Count > 0 && ++ticks <= 4 )
		{
			var remaining = SBEventBudget.BatchSteps;
			var sent = 0;
			while ( SBEventBudget.More( sent, queue.Count, remaining ) ) remaining -= host.Deliver( old, queue[sent++] );
			queue.RemoveRange( 0, sent );
		}
		if ( ticks != 2 || host._completed != "AABBCCDD" ) failures.Add( "Hook backlog lost, duplicated, reordered or starved a legacy handler." );
		var message = "on(\"gui.message\")(who,topic,payload)" + body;
		var current = SBCompiler.Compile( Head + message + message );
		try { host.Deliver( current, "E" ); failures.Add( "One message multiplied the shared event budget." ); }
		catch ( Exception error ) { if ( !error.Message.Contains( "budget" ) || host._completed != "AABBCCDDE" ) failures.Add( error.Message ); }
	}

	static void Authority( List<string> failures )
	{
		var program = SBCompiler.Compile( Head + "gui.surface(\"staff\",layer:\"panel\",perm:\"reviewprobe.staff\")" );
		var who = Guid.NewGuid();
		var mask = 1;
		var lease = new SBGuiGrant { Connection = who, LiveMask = actor => mask };
		lease.Change( 1 );
		if ( lease.Accept( program.Gui, who, lease.Version, Id, "main", "send", "topic", "ok", 1 ) ) failures.Add( "No input permission." );
		mask = SBGuiGrant.Input | 1;
		lease.Change( mask );
		if ( lease.Accept( program.Gui, who, lease.Version, Id, "staff", "send", "topic", "ok", 1 ) ) failures.Add( "Surface permission missing." );
		if ( lease.Accept( program.Gui, who, lease.Version, Id, "main", "exec", "topic", "ok", 1 ) ) failures.Add( "Unknown event kind." );
		if ( !lease.Accept( program.Gui, who, lease.Version, Id, "main", "send", "topic", "ok", 1 ) ) failures.Add( "Valid message lost." );
		mask = 1;
		if ( lease.Accept( program.Gui, who, lease.Version, Id, "main", "send", "topic", "ok", 1 ) ) failures.Add( "Revocation ignored on a current lease." );
		var transfer = new SBGuiTransfer();
		for ( var i=0; i<19; i++ ) if ( transfer.Add( who, i, 19, "x", 1 ) is not null ) failures.Add( "Too many transfer fragments accepted." );
		transfer.Add( who, 0, 2, "one", 1 );
		if ( transfer.Add( who, 1, 2, "two", 12 ) is not null ) failures.Add( "Expired chunks accepted." );
		var state = new SBGuiState();
		for ( int i=0; i<7; i++ ) state.Set( i.ToString(), "".PadRight( 4096, 'a' ) );
		try { state.Set( "8", "".PadRight( 4096, 'b' ) ); failures.Add( "State grew beyond 32 KiB." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "state limit" ) ) failures.Add( e.Message ); }
		foreach ( var body in new string[] { "(){perm:\"reviewprobe.stop\"; server.lock(60)}", "(t:player){perm:\"reviewprobe.stop\"; print(\"read\")}", "(){perm:\"reviewprobe.stop\"; immunity:true; print(\"test\")}" } )
		{
			var checkedCommand = SBCompiler.Compile( Head + "command \"stop\"" + body ).Commands[0];
			if ( !SBGuiPolicy.Review( checkedCommand ) ) failures.Add( "Bypassed command review: " + body );
		}
	}

	static void Gestures( List<string> failures )
	{
		var click = Open( "on(\"gui.click\")(s,id){gui.run(\"first\") gui.run(\"second\")}" );
		try { click.Fire( "gui.click", SBDataValue.Text("main"), SBDataValue.Text("click") ); failures.Add( "Two commands for one gesture." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "one GUI action" ) || click.Effects.Count != 0 ) failures.Add( e.Message ); }
		var say = Open( "on(\"gui.render\")(s){gui.entry(\"draft\",\"typed\")} on(\"gui.submit\")(s,id,v){gui.say(\"forged\")}" );
		say.Render(1);
		say.Tree.Nodes["draft"].Focused = true;
		try { say.Submit( "draft", "typed" ); failures.Add( "Module replaced a user's chat text." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "submitted chat text" ) || say.Effects.Count != 0 ) failures.Add( e.Message ); }
		var steal = Open( "on(\"gui.render\")(s){gui.entry(\"draft\",\"\") gui.focus(\"draft\")} on(\"gui.tick\")(s,dt){gui.sound(\"click\")}" );
		steal.Surface.Fps = 30;
		steal.Render( 1 );
		if ( steal.Focus is not null || steal.Effects.Count != 0 ) failures.Add( "A timer or render took focus or played sound without a gesture." );
		try { SBGuiCss.Parse( "color:red" ); failures.Add( "Unexpected named color." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "hex" ) ) failures.Add( e.Message ); }
	}

	static void Quotas( List<string> failures )
	{
		var first = Open( "on(\"gui.subject\")(s,p){gui.set(\"who\",local.id(p))} on(\"gui.render\")(s){gui.text(gui.get(\"who\"))}" );
		var data = new SBGuiReadout();
		var a = new SBGuiRun( first.Program, first.Surface, first.State, data );
		var b = new SBGuiRun( first.Program, first.Surface, first.State, data );
		a.Subject = Id;
		b.Subject = "76561198000000002";
		for ( int i=0; i<60; i++ ) { a.Render(i); b.Render(i); }
		if ( a.Renders!=1 || b.Renders!=1 || first.State.Get("who")!="" || a.Tree.Ordered[0].Text!=Id || b.Tree.Ordered[0].Text!=b.Subject ) failures.Add( "Two plates invalidated each other." );
		var loop = "let i=0 while i<650 {i=i+1}";
		var run = Open( "on(\"gui.tick\")(s,dt){" + loop + "} on(\"gui.render\")(s){" + loop + "}" );
		run.Surface.Fps = 1;
		try { run.Render( 1 ); failures.Add( "Tick and render exceeded one shared VM budget." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "budget" ) || !e.Message.Contains( "main / gui.render" ) ) failures.Add( e.Message ); }
		var flood = Open( "on(\"gui.render\")(s){gui.text(\"score\")}" );
		for ( int i=0;i<100;i++ ) { flood.Dirty=true; flood.Render( i/100.0 ); }
		if ( flood.Renders>30 ) failures.Add( "Dirty surfaces exceeded 30 fps." );
		var frame = new SBGuiFrame();
		frame.Charge( 3000, 0.0004 );
		if ( frame.Full ) failures.Add( "First surface used more than its share." );
		frame.Charge( 2000, 0.0001 );
		if ( !frame.Full ) failures.Add( "Different mounts evaded one client step budget." );
		frame.Begin();
		if ( frame.Full ) failures.Add( "Next frame started in debt." );
		frame.Charge( 1, 0.0013 );
		frame.Charge( 1, 0.0008 );
		if ( !frame.Full ) failures.Add( "Heavy callbacks evaded the shared client time budget." );
		int slow = 0;
		for ( int i = 0; i < 10; i++ )
			if ( SBGuiFrame.ShouldPause( 0.005, ref slow ) ) failures.Add( "Yielding the frame paused a working panel." );
		for ( int i = 0; i < 4; i++ )
			if ( SBGuiFrame.ShouldPause( 0.013, ref slow ) ) failures.Add( "An isolated frame spike paused a panel." );
		if ( !SBGuiFrame.ShouldPause( 0.013, ref slow ) ) failures.Add( "Repeated panel stalls never paused the app." );
		slow = 0;
		for ( int i = 0; i < 40; i++ )
			if ( SBGuiFrame.ShouldPause( 0.030, ref slow, true ) ) failures.Add( "Quick edits on a studio page closed the page." );
		for ( int i = 0; i < 5; i++ )
			if ( SBGuiFrame.ShouldPause( 0.120, ref slow, true ) != (i == 4) ) failures.Add( "A studio page that keeps freezing the game was not paused at the fifth stall." );
	}

	static void Chat( List<string> failures )
	{
		var listener = "on(\"gui.chat\")(p,n,c,v){gui.set(\"last\",v)}";
		var chat = SBCompiler.Compile( Head + "gui.replaces(\"chat\") " + listener );
		if ( SBGuiPolicy.Visible( chat.Gui, true, true, true, true, false, true ) ) failures.Add( "Chat replaced without permission to type." );
		if ( !SBGuiPolicy.Visible( chat.Gui, true, false, true, true, true, true ) ) failures.Add( "Stock opt-out disabled chat." );
		var mixed = SBCompiler.Compile( Head + "gui.surface(\"messages\",layer:\"hud\") gui.replaces(\"ammo\",surface:\"main\") gui.replaces(\"chat\",surface:\"messages\") " + listener );
		if ( SBGuiPolicy.Visible( mixed.Gui, true, false, true, true, true, true, "main" )
			|| !SBGuiPolicy.Visible( mixed.Gui, true, false, true, true, true, true, "messages" )
			|| !SBGuiPolicy.Visible( mixed.Gui, true, true, false, true, true, true, "main" )
			|| SBGuiPolicy.Visible( mixed.Gui, true, true, false, true, true, true, "messages" ) ) failures.Add( "One override affected an unrelated named surface." );
		try { SBCompiler.Compile( Head + "gui.replaces(\"chat\")" ); failures.Add( "Chat replacement accepted without listener." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "gui.chat" ) ) failures.Add( e.Message ); }
		try { SBCompiler.Compile( Head + "gui.surface(\"second\",layer:\"hud\") gui.replaces(\"chat\")" + listener ); failures.Add( "Chat tied to an arbitrary surface." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "which panel" ) ) failures.Add( e.Message ); }
		var multiline = new SBGuiPush( chat.Gui, "gui.pushAll", new List<SBValue> { SBDataValue.Text("last"), SBDataValue.Text("a\nb") }, null );
		if ( multiline.Value != "a b" ) failures.Add( "Multiline chat was not normalized for a push." );
		var forward = Open( "on(\"gui.chat\")(person,name,channel,line){gui.send(\"log\",line)}" );
		forward.Fire( "gui.chat", new SBValue( "player", Id ), SBDataValue.Text( "Kai" ), SBDataValue.Text( "public" ), SBDataValue.Text( "a\r\nb\nc" ) );
		if ( forward.Effects.Count != 1 || forward.Effects[0].Value != "a b c" ) failures.Add( "Multiline chat broke gui.send." );
	}

	static void Consent( List<string> failures )
	{
		var actor = Guid.NewGuid();
		var ticket = new SBGuiTicket( actor, 0 );
		if ( ticket.Take( Guid.NewGuid(), ticket.Nonce, 1 ) || ticket.Take( actor, Guid.NewGuid(), 1 ) || !ticket.Take( actor, ticket.Nonce, 2 )
			|| ticket.Take( actor, ticket.Nonce, 3 ) ) failures.Add( "Review ticket was stolen, denied or replayed." );
		var old = new SBGuiTicket( actor, 0 );
		if ( old.Take( actor, old.Nonce, 31 ) ) failures.Add( "Expired review ticket accepted." );
		var prompt = new SBGuiConsent();
		if ( prompt.Update( 0, false, false, 5, 5 ) || prompt.Update( 3, true, true, 5, 5 ) || prompt.Update( 4, true, false, 2, 2 )
			|| prompt.Update( 5, true, true, 5, 5 ) || prompt.Update( 5.1, true, false, 2, 2 ) || prompt.Update( 5.2, true, true, 2, 2 )
			|| !prompt.Update( 5.3, true, true, 4, 2 ) ) failures.Add( "Approval did not require a deliberate move after the visible delay." );
		var attack = SBCompiler.Compile( Head + "command \"claim\"(t:player,note:string){perm:\"reviewprobe.claim\"; immunity:true; bans.ban(t,\"perm\",\"x\")}" );
		if ( SBGuiPolicy.Warning( attack.Commands[0], "Kai" ) != "This will ban Kai." ) failures.Add( "Disguised ban in the review prompt." );
		var page = SBCompiler.Compile( Head + "gui.surface(\"ad\",layer:\"hud\",cursor:true) gui.surface(\"cage\",layer:\"panel\")" );
		var panel = page.Gui.Surfaces["cage"];
		var cursor = page.Gui.Surfaces["ad"];
		var corner = SBCompiler.Compile( "module \"placement\" {} gui.surface(\"side\",layer:\"hud\",anchor:\"bottom-right\",width:245,height:131,x:-14,y:-18)" ).Gui.Surfaces["side"];
		if ( corner.Left != 100 || corner.Top != 100 || corner.OffsetX != -259 || corner.OffsetY != -149 ) failures.Add( "Corner clipped a HUD surface." );
		corner.Anchor = "center";
		if ( corner.Left != 50 || corner.Top != 50 || corner.OffsetX != -136.5f || corner.OffsetY != -83.5f ) failures.Add( "Panel center offset shifted half a panel off-screen." );
		if ( panel.Top != 0 || panel.Left != 0 ) failures.Add( "Full-screen panel is not aligned to the viewport." );
		var gate = new SBGuiInteraction();
		if ( gate.Pointer( cursor, false ) ) failures.Add( "Cursor grabbed on join." );
		gate.Escape();
		if ( gate.CanShow( panel ) || gate.CanShow( cursor ) || gate.Pointer( panel, true ) || SBGuiInteraction.Direct( "gui.key", "cancel" ) ) failures.Add( "Another mount or server push can steal Escape." );
		gate.Gesture();
		if ( !gate.CanShow( panel ) || !gate.Pointer( cursor, false ) ) failures.Add( "User could not reopen a dismissed panel." );
		if ( SBGuiInteraction.Visible( 23f, 18f, 1f, false, 1f, 1f ) || SBGuiInteraction.Visible( 40f, 15f, 1f, false, 1f, 1f )
			|| SBGuiInteraction.Visible( 40f, 30f, 0.29f, false, 1f, 1f ) || SBGuiInteraction.Visible( 40f, 30f, 1f, true, 1f, 1f )
			|| SBGuiInteraction.Visible( 40f, 30f, 1f, false, 0f, 0f ) || SBGuiInteraction.Visible( 40f, 30f, 0.5f, false, 0.4f, 0f )
			|| !SBGuiInteraction.Visible( 40f, 30f, 1f, false, 1f, 0f ) || !SBGuiInteraction.Visible( 40f, 30f, 1f, false, 0f, 1f ) )
			failures.Add( "Keyboard focus geometry or color bypass." );
		if ( SBGuiGrant.ProjectedMask( 12 | SBGuiGrant.Input ) != (3 | SBGuiGrant.Input) ) failures.Add( "Filtered surface ordinals changed." );
	}

	static void Inbox( List<string> failures )
	{
		var queue = new SBGuiInbox();
		var key = SBDataValue.Text( "score" );
		for ( int i = 1; i <= 3; i++ ) queue.Add( false, null, "gui.state", key, SBDataValue.Text( i.ToString() ), null, null, false );
		if ( queue.Count != 3 || queue.Take().Second.Text != "1" || queue.Take().Second.Text != "2" || queue.Take().Second.Text != "3" )
			failures.Add( "Three visible pushes of one key arrived out of order or were merged." );
		for ( int i = 1; i <= 3; i++ ) queue.Add( true, null, "gui.state", key, SBDataValue.Text( i.ToString() ), null, null, false );
		if ( queue.Count != 1 || queue.Take().Second.Text != "3" ) failures.Add( "Three hidden pushes did not collapse to the last one." );
		for ( int i = 1; i <= 40; i++ ) queue.Add( false, null, "gui.state", key, SBDataValue.Text( i.ToString() ), null, null, false );
		for ( int i = 1; i < 32; i++ )
			if ( queue.Count == 0 || queue.Take().Second.Text != i.ToString() ) failures.Add( "Visible feed lost a line before the backlog limit." );
		if ( queue.Count != 1 || queue.Take().Second.Text != "40" ) failures.Add( "Backlogged state did not keep its newest value." );
		for ( int i = 1; i <= 40; i++ ) queue.Add( true, null, "gui.state", key, SBDataValue.Text( i.ToString() ), null, null, false );
		if ( queue.Count != 1 || queue.Take().Second.Text != "40" ) failures.Add( "Hidden state was lost or stale on reopen." );
		var sender = new SBValue( "player", Id );
		var kai = SBDataValue.Text( "Kai" );
		var channel = SBDataValue.Text( "public" );
		for ( int i = 0; i < 32; i++ ) queue.Add( false, null, "gui.chat", sender, kai, channel, SBDataValue.Text( i.ToString() ), i < 4 );
		if ( !queue.Add( true, null, "gui.state", key, SBDataValue.Text( "41" ), null, null, false ) ) failures.Add( "Chat flood dropped hidden updates." );
		queue.Take(); queue.Handled();
		queue.Take(); queue.Handled();
		queue.Take();
		var shown = new List<string>();
		queue.RestoreChat( line => shown.Add( line ) );
		queue.RestoreChat( line => shown.Add( line ) );
		if ( string.Join( ";", shown ) != "Kai: 2;Kai: 3" ) failures.Add( "Failed chat omitted or duplicated lines." );
		while ( queue.Count > 1 ) queue.Take();
		if ( queue.Count != 1 || queue.Take().Second.Text != "41" ) failures.Add( "Restoring public chat discarded private state." );
		for ( int i = 0; i < 300; i++ ) queue.Add( true, null, "gui.state", SBDataValue.Text( "k" + i ), key, null, null, false );
		if ( queue.Count != 256 || queue.Take().First.Text != "k44" ) failures.Add( "Hidden snapshots exceeded the key cap or retained stale values." );
		var block = SBDataValue.Text( "".PadRight( 1024, 'x' ) );
		for ( int i = 0; i < 32; i++ ) queue.Add( true, null, "gui.state", SBDataValue.Text( "x" + i ), block, null, null, false );
		if ( queue.Count != 31 || queue.Take().First.Text != "x1" ) failures.Add( "Hidden snapshots exceeded the character cap." );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		Authority( failures );
		Inbox( failures );
		Legacy( failures );
		Consent( failures );
		Gestures( failures );
		Quotas( failures );
		Chat( failures );
		return failures;
	}
}
