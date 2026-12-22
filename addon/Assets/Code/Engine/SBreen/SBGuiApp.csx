/// <summary>One authorized module. A new revision discards the old UI, local state and all queued effects.</summary>
public sealed class SBGuiApp
{
	public SBGuiClient Client;
	public SBHub Hub;
	public Guid Version;
	public int Mask;
	public SBProgram Program;
	public SBGuiLocal Reader;
	public SBGuiState State = new SBGuiState();
	public List<SBGuiMount> Mounts = new List<SBGuiMount>();
	public string Css;
	public bool Failed;
	public bool Workbench;
	public SBDesignSession Designs;
	public SBFollowSet Follow;
	public SBGuiTemplates Templates;
	public bool Paused => _paused;
	public bool Blocked => _paused || (Workbench ? !Client.WorkbenchAllowed( this ) : Client.Suspended);
	public bool InputAllowed => (Mask & SBGuiGrant.Input) != 0 && !Blocked && !Failed;
	public SBGuiInteraction Interaction = new SBGuiInteraction();
	bool _paused;
	int _first, _slow, _withdrawal, _fullWithdrawal, _publication;
	public bool Chat => (Mask & SBGuiGrant.Chat) != 0 && Program.Gui.Replaces.Contains( "chat" );
	public bool Board => Program.Gui.Replaces.Contains( "scoreboard" );
	public bool ScoreSurface( string id ) => !Program.Gui.Targets.ContainsKey( "scoreboard" ) || Program.Gui.Targets["scoreboard"] == id;
	public bool Typing;
	SBWindowLimit _network = new SBWindowLimit( 8, 5 );
	SBWindowLimit _chat = new SBWindowLimit( 4, 5 );
	SBGuiInbox _events = new SBGuiInbox();
	Action<string> _displayChat = line => { if ( Sandbox.Platform.Chat.Enabled ) Sandbox.Platform.Chat.AddText( line ); };

	public SBGuiApp( SBGuiClient client, SBHub hub, Guid version, int mask, SBProgram program, bool workbench = false )
	{
		Client = client;
		Hub = hub;
		Version = version;
		Mask = mask;
		Program = program;
		Reader = new SBGuiLocal( hub, program, version );
		Css = SBGuiView.Sheet( program.Gui );
		Workbench = workbench;
		if ( workbench ) return;
		if ( program.Gui.Designs is not null ) Designs = new SBDesignSession( program.Gui.Designs );
		if ( program.Gui.Templates is not null ) Templates = new SBGuiTemplates( program, Designs, true );
		if ( program.Capabilities.Contains( "gui.follow" ) )
			foreach ( var layer in program.Gui.Surfaces.Values )
				if ( layer.Layer == "nameplate" && (layer.Bit & mask) != 0 ) { Follow = new SBFollowSet( this ); break; }
		foreach ( var surface in program.Gui.Surfaces.Values )
		{
			if ( (surface.Bit & Mask) == 0 || surface.Layer == "world" || surface.Layer == "nameplate" ) continue;
			Mounts.Add( new SBGuiMount( this, surface, null, "" ) );
		}
	}

	public void Stop()
	{
		Failed = true;
		Reader.Withdraw();
		Typing = false;
		Follow?.Stop();
		_events.RestoreChat( _displayChat );
		for ( int i = 0; i < Mounts.Count; i++ ) Mounts[i].Remove();
	}

	public void Fail( Exception error )
	{
		if ( Failed ) return;
		Stop();
		Log.Warning( "sBreen GUI " + Program.Id + ": " + SBChatText.Clean( error.Message, 220 ) );
	}

	public bool Active( string area )
	{
		if ( Failed || Blocked || !Program.Gui.Replaces.Contains( area ) ) return false;
		var id = Program.Gui.Targets.ContainsKey( area ) ? Program.Gui.Targets[area] : "";
		if ( area == "nameplates" && Follow is not null ) return Follow.Active( id );
		for ( int i = 0; i < Mounts.Count; i++ ) if ( Mounts[i].Active && (id == "" || Mounts[i].Run.Surface.Id == id) ) return true;
		return false;
	}

	public void Show( string id, bool visible, bool gesture = false )
	{
		for ( int i = 0; i < Mounts.Count; i++ ) if ( Mounts[i].Run.Surface.Id == id ) Mounts[i].Request( visible, gesture );
	}

	public void Gesture()
	{
		if ( Interaction.Engaged ) return;
		Interaction.Gesture();
		foreach ( var mount in Mounts ) if ( mount.Open && mount.View.IsValid() ) mount.View.Pointer();
	}

	public void Escape()
	{
		Interaction.Escape();
		_events.CancelInput();
		foreach ( var mount in Mounts ) mount.Escape();
	}

	public void Key( string action )
	{
		if ( !InputAllowed ) return;
		if ( action != "scoreboard-up" ) Gesture();
		SBGuiMount selected = null;
		for ( int i = 0; i < Mounts.Count; i++ )
		{
			var mount = Mounts[i];
			if ( mount.External || (action == "scoreboard" || action == "scoreboard-up") && !ScoreSurface( mount.Run.Surface.Id ) ) continue;
			if ( action == "chat" )
			{
				if ( mount.Run.Surface.Id == Program.Gui.ChatSurface ) { selected = mount; break; }
				continue;
			}
			if ( selected is null ) selected = mount;
			if ( mount.Run.Surface.Key != action ) continue;
			mount.Request( !mount.Wanted, true );
			selected = mount;
		}
		if ( selected is not null ) selected.Event( "gui.key", action, "" );
	}

	public bool Enqueue( SBGuiMount origin, string name, SBValue first, SBValue second, SBValue third = null, SBValue fourth = null, bool replacesChat = false )
	{
		if ( Failed || name != "gui.submit" && !Program.Capabilities.Contains( "events." + name ) ) return false;
		var unavailable = _paused || Client.Hidden || Mounts.Count == 0 || name == "gui.state" && !Workbench && Client.Suspended;
		return _events.Add( unavailable, origin?.Run, name, first, second, third, fourth, replacesChat );
	}

	void Dispatch()
	{
		// A studio page finishes drawing before it reacts. What waits is a few frames old at most.
		if ( Workbench ) foreach ( var mount in Mounts ) if ( mount.Run.Drawing ) return;
		for ( int n = _events.Count; n > 0 && Mounts.Count > 0 && !Client.Frame.Full && !Blocked && !Failed; n-- )
		{
			var item = _events.Take();
			var mount = Mounts[0];
			if ( item.Origin is not null )
			{
				if ( !InputAllowed || item.Origin.Closed ) continue;
				foreach ( var candidate in Mounts ) if ( candidate.Run == item.Origin ) { mount = candidate; break; }
				if ( mount.Run != item.Origin || item.Name != "gui.key" && !mount.Active ) continue;
			}
			var run = mount.Run;
			var start = RealTime.NowDouble;
			var steps = run.TotalSteps;
			run.Now( start );
			if ( item.Name == "gui.submit" ) run.Submit( item.Second.Text, item.Third.Text );
			else run.Fire( item.Name, item.First, item.Second, item.Third, item.Fourth );
			if ( run.Effects.Count > 0 ) Flush( mount, start );
			_events.Handled();
			Charge( start, run.TotalSteps - steps );
		}
	}

	public void Charge( double start, int steps )
	{
		var elapsed = RealTime.NowDouble - start;
		Client.Frame.Charge( steps, elapsed );
		if ( steps == 0 || _paused ) return;
		if ( !SBGuiFrame.ShouldPause( elapsed, ref _slow, Workbench ) ) return;
		_paused = true;
		Suspend();
		var message = "Superuser paused " + Program.Id + " because its panels slowed the game. Use /panels on to retry.";
		Log.Warning( message );
		if ( Sandbox.Platform.Chat.Enabled ) Sandbox.Platform.Chat.AddText( message );
	}

	public void TemplateError( SBGuiMount mount, Exception error )
	{
		if ( mount is null || mount.Run.Templates is null ) { Fail( error ); return; }
		if ( mount.Run.Closed ) return;
		mount.Run.Closed = true;
		if ( mount.View.IsValid() ) mount.View.Suspend();
		Log.Warning( Program.Id + " / " + mount.Run.Surface.Id + " display stopped until the next publication: " + error.Message );
	}

	public void Retry()
	{
		_paused = false;
		_slow = 0;
	}

	public void Suspend()
	{
		Typing = false;
		if ( _paused || Client.Hidden ) _events.RestoreChat( _displayChat );
		Follow?.Suspend();
		_events.CancelInput();
		foreach ( var mount in Mounts ) if ( mount.View.IsValid() ) mount.View.Suspend();
	}

	public void Tick( Sandbox.UI.Panel root, double now )
	{
		if ( Failed ) return;
		Typing = false;
		try
		{
			if ( !Workbench && Reader.Update() ) State.Revision++;
			if ( !Workbench && _withdrawal != Reader.Withdrawal )
			{
				var full = _fullWithdrawal != Reader.FullWithdrawal;
				_fullWithdrawal = Reader.FullWithdrawal;
				_withdrawal = Reader.Withdrawal;
				foreach ( var item in Mounts )
				{
					if ( !full )
					{
						if ( (item.Run.Subject != "" || item.Run.Templates is not null) && Reader.Withdrawn( item.Run.Subject ) ) item.Withdraw();
						continue;
					}
					item.Run.Revoke();
					if ( item.View.IsValid() ) item.View.Suspend();
				}
			}
			if ( Templates is not null && _publication != Templates.Version )
			{
				_publication = Templates.Version;
				foreach ( var item in Mounts ) if ( item.Run.Closed && item.Run.Templates is not null )
				{
					item.Run.Closed = false;
					item.Run.Revoke();
				}
			}
			if ( Blocked ) { Suspend(); return; }
			Follow?.Tick( root, now );
			if ( _events.Count > 0 ) Dispatch();
			if ( Failed || Blocked ) return;
			for ( int n = Mounts.Count; n > 0 && Mounts.Count > 0 && !Client.Frame.Full; n-- )
			{
				if ( _first >= Mounts.Count ) _first = 0;
				var i = _first;
				var mount = Mounts[i];
				if ( mount.Follow is not null ) { _first++; continue; }
				if ( mount.External && (!mount.Parent.IsValid() || mount.Parent.IsDeleting) )
				{
					mount.Remove();
					Mounts.RemoveAt( i );
					continue;
				}
				_first++;
				if ( mount.Run.Closed || mount.Idle( now ) ) continue;
				var before = mount.Run.TotalSteps;
				var start = RealTime.NowDouble;
				try { mount.Tick( root, now ); }
				catch ( Exception error ) { TemplateError( mount, error ); }
				Charge( start, mount.Run.TotalSteps - before );
				if ( Failed || Blocked ) return;
			}
			foreach ( var mount in Mounts ) if ( mount.Active && mount.View.Typing ) { Typing = true; break; }
		}
		catch ( Exception error ) { Fail( error ); }
	}

	public void Flush( SBGuiMount mount, double now )
	{
		var run = mount.Run;
		var pending = run.Effects;
		var count = pending.Count;
		if ( count == 0 ) return;
		for ( int i = 0; i < count && !Failed; i++ )
		{
			var effect = pending[i];
			var key = effect.Topic;
			if ( effect.Kind == "gui.show" || effect.Kind == "gui.hide" )
			{
				Show( key, effect.Kind == "gui.show", effect.Gesture );
			}
			else if ( effect.Kind == "gui.refresh" )
			{
				foreach ( var target in Mounts ) if ( target.Run.Surface.Id == key ) target.Run.Dirty = true;
			}
			else if ( effect.Kind == "gui.sound" )
			{
				if ( !Blocked && Client.Audio.Allow( now ) ) Sound.Play( key == "click" ? "ui.select" : "ui.hover" );
			}
			else if ( InputAllowed && effect.Kind == "gui.say" )
			{
				if ( (Mask & SBGuiGrant.Chat) != 0 && _chat.Allow( now ) ) Client.Say( effect.Value, key );
			}
			else if ( InputAllowed && _network.Allow( now ) )
			{
				var kind = effect.Kind == "gui.run" ? "run" : "send";
				if ( SuperuserHost.IsHostMachine() ) SBGuiHost.Receive( Hub, Connection.Local, Program.Id, Version, run.Surface.Id, kind, key, effect.Value );
				else Hub.GuiInput( Program.Id, Version, run.Surface.Id, kind, key, effect.Value );
			}
		}
		if ( !Failed ) pending.RemoveRange( 0, count );
	}
}
