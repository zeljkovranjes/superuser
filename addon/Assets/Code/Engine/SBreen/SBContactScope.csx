/// <summary>Authority for exactly one host-observed contact. No callable accepts a target handle.</summary>
public sealed class SBContactScope
{
	public SBContacts Owner;
	public SBContactSubject Subject;
	public SBContactRow Row;
	public Connection Actor;
	public Connection Other;
	public string Event;
	public string Phase;
	public string Asset = "";
	public string Alternate = "";
	public bool Probe;
	public int Part;
	public bool Denied;
	public float Scale = 1f;
	public string Terminal = "";
	public List<SBValue> TerminalArgs;
	List<SBValue> _freeze;
	string _feedback = "";
	List<string> _signals;
	int _signalPart = -1;
	float _now;
	string _id;

	public SBContactScope( SBContacts owner, SBContactSubject subject, SBContactRow row, Connection actor, string hook, string phase )
	{
		Owner = owner;
		Subject = subject;
		Row = row;
		Actor = actor;
		Event = hook;
		Phase = phase;
		_now = RealTime.Now;
		_id = SuperuserHostState.PlayerId( actor );
	}

	bool Free()
	{
		if ( Phase != "enter" || _id is null || _id == Row.Author || _now < Subject.FreeAt || Terminal != "" ) return false;
		var state = Owner.Instance.State;
		if ( !Owner.Granted( Row, "admin.players.jail", _id ) || state.Resolver.Immunity( Row.Author ) <= state.Resolver.TargetImmunity( _id ) ) return false;
		Subject.FreeAt = _now + 1f;
		var audit = Guid.NewGuid().ToString();
		var targets = new List<string> { _id };
		var summary = Owner.Instance.Program.Id + " " + Row.Id;
		if ( state.Audit( audit, SuperuserAuditStage.Intent, Row.Author, Row.Author, "contact.free", summary, targets, "", "" ) is null ) return false;
		var released = Owner.Gameplay.Free( Actor, Row );
		state.Audit( audit, SuperuserAuditStage.Outcome, Row.Author, Row.Author, "contact.free", summary, targets, released ? "success" : "nochange", "" );
		return released;
	}

	bool Member( string field, Connection actor )
	{
		var id = SuperuserHostState.PlayerId( actor );
		if ( id is null || field == "" || Owner.Instance.State.Vanish.IsVanished( id ) ) return false;
		var tokens = Row.Tokens( field );
		if ( tokens.Contains( id ) ) return true;
		foreach ( var rank in Owner.Instance.State.Resolver.DirectRanks( id ) ) if ( tokens.Contains( rank ) ) return true;
		foreach ( var token in tokens )
		{
			if ( !token.StartsWith( "team:" ) || token.Length <= 5 || !SuperuserKey.IsValid( token.Substring( 5 ) ) ) continue;
			var body = Owner.Host.Adapter.Body( actor );
			if ( body is not null && body.IsValid() && body.Tags.Has( token ) ) return true;
		}
		return false;
	}

	public SBValue Call( string name, List<SBValue> args )
	{
		if ( name == "contact.free" && Event == "contact.player" ) return SBDataValue.Bool( Free() );
		if ( name == "contact.id" ) return SBDataValue.Text( Row.Id );
		if ( name == "contact.name" ) return SBDataValue.Text( Row.Name );
		if ( name == "contact.lookup" ) return SBDataValue.Text( Row.Lookup( args[0].Text, args[1].Text ) );
		if ( name == "contact.otherMember" && Event == "contact.attempt" ) return SBDataValue.Bool( Member( Row.Value( Part, args[0].Text ), Other ) );
		if ( name == "contact.admin" )
		{
			var rank = _id is null ? "" : Owner.Instance.State.Resolver.RankGroup( _id );
			return SBDataValue.Bool( _id is not null && (rank == SuperuserGroup.OwnerId || rank == "admin" || Superuser.IsAdmin( Actor )) );
		}
		if ( name == "contact.held" )
		{
			var item = Event == "contact.attempt" ? Owner.Host.Adapter.Body( Actor ) : Subject.Root;
			return SBDataValue.Bool( item is not null && item.IsValid() && Owner.Gameplay.Held( item ) );
		}
		if ( name == "contact.tag" && Event == "contact.attempt" )
		{
			var key = args[0].Text;
			var hit = Owner.Hit;
			return SBDataValue.Bool( (Phase == "damage.in" || Phase == "damage.out") && hit is not null && SuperuserKey.IsValid( key )
				&& (hit.Tags.Has( key ) || key == "explosion" && hit.IsExplosion) );
		}
		if ( name == "contact.combat" ) return SBDataValue.Number( _id is null ? 1000000f : Owner.Gameplay.Combat( Actor ) );
		if ( name == "contact.age" ) return SBDataValue.Number( Subject.Row == Row ? Math.Max( 0f, _now - Subject.Entered ) : 0f );
		if ( name == "contact.elapsed" && Event == "contact.player" ) return SBDataValue.Number( Subject.Elapsed( Row.Id, _now ) );
		if ( name == "contact.value" || name == "contact.number" || name == "contact.flag" || name == "contact.matches" || name == "contact.member" )
		{
			var text = Row.Value( Part, args[0].Text );
			if ( name == "contact.value" ) return SBDataValue.Text( text );
			if ( name == "contact.flag" ) return SBDataValue.Bool( text == "true" );
			if ( name == "contact.number" ) return SBDataValue.Number( SuperuserArgumentParser.IsNumber( text ) ? SuperuserArgumentParser.ReadNumber( text ) : 0.0 );
			if ( name == "contact.member" ) return SBDataValue.Bool( Member( text, Actor ) );
			var value = args[1].Text;
			if ( Phase == "tool" && value == Asset ) return SBDataValue.Bool( Row.MatchesTool( text, value ) );
			return SBDataValue.Bool( Row.Matches( text, value ) || value == Asset && Alternate != "" && Row.Matches( text, Alternate ) );
		}
		var spec = SBCatalog.Find( name );
		if ( spec is null || spec.Context != Event || spec.Result != "void" ) throw new Exception( "Contact operation outside its callback." );
		if ( Event == "contact.attempt" ) Decision( name, args );
		else if ( Event == "contact.entity" )
		{
			if ( Terminal == "" && Owner.Granted( Row, SuperuserPermissions.ScriptProps, _id ) ) Terminal = name;
		}
		else PlayerEffect( name, args );
		return new SBValue( "nil", "" );
	}

	void Decision( string name, List<SBValue> args )
	{
		if ( name == "contact.deny" ) Denied = true;
		else if ( name == "contact.scale" && (Phase == "damage.in" || Phase == "damage.out") )
		{
			var factor = SuperuserArgumentParser.ReadNumber( args[0].Text );
			var victim = Phase == "damage.in" ? _id : SuperuserHostState.PlayerId( Other );
			if ( factor > 1 && !Owner.Granted( Row, "admin.players.hp", victim ) ) return;
			if ( factor >= 0 && factor <= 10 ) Scale = (float)Math.Min( 10.0, Scale * factor );
		}
		else if ( !Probe && name == "contact.feedback" ) _feedback = SBChatText.Clean( args[0].Text, 180 );
		else if ( !Probe && name == "contact.freeze" ) _freeze = args;
	}

	public void CompleteDecision()
	{
		if ( Probe || !Denied ) return;
		var offender = Actor;
		if ( Phase == "damage.in" )
		{
			if ( Asset != "pvp" || Other is null || Other == Actor ) return;
			offender = Other;
		}
		var id = SuperuserHostState.PlayerId( offender );
		if ( id is null || Owner.Instance.State.FindPlayer( id ) != offender ) return;
		var target = Owner.ForActor( offender );
		if ( _feedback != "" && _now >= target.MessageAt )
		{
			target.MessageAt = _now + 1f;
			Superuser.Notify( offender, _feedback );
		}
		if ( _freeze is null || _now < target.FreezeAt || !Owner.Granted( Row, "admin.players.freeze", id ) ) return;
		var seconds = SuperuserArgumentParser.ReadNumber( _freeze[0].Text );
		if ( seconds < 0.1 || seconds > 30 || !Owner.Audit( Row, "contact.freeze", id ) ) return;
		target.FreezeAt = _now + (float)seconds + 1f;
		Owner.Gameplay.Issuer = Row;
		try { Owner.Gameplay.Effect( offender, "contact.freeze", _freeze, "attempt", Row.Shape ); }
		finally { Owner.Gameplay.Issuer = null; }
	}

	void Signal( List<SBValue> args )
	{
		if ( Phase == "stay" || _signalPart == Part || _signals is not null && _signals.Count >= 4 ) return;
		if ( _now < (Phase == "exit" ? Subject.ExitSignalAt : Subject.SignalAt) ) return;
		var instance = Owner.Instance;
		var key = args[0].Text;
		var value = args[1].Text;
		foreach ( var handler in instance.Program.Commands )
		{
			if ( handler.Name != key && handler.QualifiedName != key ) continue;
			if ( !instance.State.Has( _id, handler.Perm ) || !SBContactRow.SafeCommand( handler, instance.Records.Schema.Perm, value )
				|| instance.State.Dispatcher.OwnerOf( handler.QualifiedName ) != instance.Program.Id ) return;
			var tokens = new List<string> { handler.QualifiedName };
			if ( handler.Args.Count != 0 ) tokens.Add( value );
			_signals ??= new List<string>();
			_signals.Add( SuperuserTokenizer.Join( tokens, 0 ) );
			_signalPart = Part;
			return;
		}
	}

	// Only after the callback has relinquished its scope. Dispatch still runs the real caller's
	// permission checks and command vetoes. Never call the handler directly or execute as console.
	public void FlushSignal()
	{
		if ( _signals is null || Owner.Instance.State.FindPlayer( _id ) != Actor ) return;
		if ( Phase == "exit" ) Subject.ExitSignalAt = _now + 1f;
		else Subject.SignalAt = _now + 1f;
		var state = Owner.Instance.State;
		var saved = state.Invocation;
		try
		{
			foreach ( var line in _signals )
			{
				if ( Owner.Instance.Failed ) break;
				SuperuserCommandRunner.Run( state, Owner.Host, Actor, line );
			}
		}
		finally { state.BeginInvocation( saved ); }
	}

	void PlayerEffect( string name, List<SBValue> args )
	{
		if ( _id is null ) return;
		if ( name == "contact.signal" ) { Signal( args ); return; }
		if ( name == "contact.banner" )
		{
			if ( _now < Subject.BannerAt ) return;
			Subject.BannerAt = _now + 0.25f;
		}
		else if ( name == "contact.outline" )
		{
			if ( _now < Subject.OutlineAt ) return;
			Subject.OutlineAt = _now + 0.5f;
		}
		else if ( name == "contact.sound" )
		{
			if ( _now < Subject.SoundAt ) return;
			Subject.SoundAt = _now + 0.5f;
		}
		else
		{
			var terminal = name == "contact.push" || name == "contact.kill" || name == "contact.travel" || name == "contact.spawn";
			if ( Terminal != "" || Phase == "exit" && name != "contact.travel" ) return;
			var grant = "admin.players.movement";
			if ( name == "contact.travel" || name == "contact.push" ) grant = "admin.players.teleport";
			else if ( name == "contact.spawn" ) grant = "admin.players.respawn";
			else if ( name == "contact.kill" ) grant = "admin.players.slay";
			else if ( name == "contact.health" ) grant = "admin.players.hp";
			if ( !Owner.Granted( Row, grant, _id ) ) return;
			if ( terminal )
			{
				if ( name == "contact.travel" && SBGeometry.Single( args[0].Text ) is null ) return;
				Terminal = name;
				TerminalArgs = args;
				return;
			}
			if ( _now >= Subject.AuditAt )
			{
				if ( !Owner.Audit( Row, name, _id ) ) return;
				Subject.AuditAt = _now + 30f;
			}
			if ( name == "contact.release" ) { Owner.Gameplay.Release( Subject.Root ); return; }
		}
		Owner.Gameplay.Effect( Actor, name, args, Phase, Row.Shape );
	}
}
