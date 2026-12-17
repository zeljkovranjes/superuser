/// <summary>One host-owned vote, followed by at most one time-limited request for staff approval.</summary>
public sealed class SuperuserVotesNet : Component
{
	[Sync( SyncFlags.FromHost )] public string Question { get; set; } = "";
	[Sync( SyncFlags.FromHost )] public int Yes { get; set; }
	[Sync( SyncFlags.FromHost )] public int No { get; set; }

	SuperuserVotesBallot _vote;
	Guid _mapStarter;
	Guid _reviewer;

	protected override void OnUpdate()
	{
		if ( _vote is null || !SuperuserHost.IsHostMachine() ) return;
		var now = RealTime.Now;
		if ( now < _vote.Ends && _reviewer == Guid.Empty ) return;
		if ( !Superuser.IsReady() ) return;
		if ( _vote.Moderation && !Superuser.SettingBool( "votes.moderation" ) ) ModerationOff();
		else if ( !_vote.Reviewing ) Finish( now );
		else if ( now >= _vote.Ends ) Cancel( "Staff confirmation expired" );
		else Apply();
	}

	public void Handle( Connection caller, string choice )
	{
		var answer = SuperuserVotesCommands.Answer( choice );
		if ( answer != "" )
		{
			Cast( caller, answer == "yes" );
			return;
		}

		if ( caller is not null && !Superuser.Has( caller, SuperuserVotesCommands.Open ) )
		{
			Superuser.Refuse( "denied", "You can't start a vote." );
			return;
		}
		if ( _vote is not null )
		{
			Superuser.Refuse( "conflict", _vote.Reviewing ? "A vote is waiting for staff confirmation." : "A vote is already open." );
			return;
		}

		var state = SuperuserHost.Find( Scene ).State;
		var id = SuperuserHostState.PlayerId( caller );
		if ( id is not null && state.Data.Ledger.Active( id, SuperuserModerationKind.VoiceGag, SuperuserHostState.Now() ) is not null )
		{
			Superuser.Refuse( "denied", "You can't start a vote while gagged." );
			return;
		}

		var vote = SuperuserVotesBallot.Parse( choice );
		if ( vote is null )
		{
			Superuser.Refuse( "invalid", $"Give a question (up to {SuperuserVotesBallot.MaximumLength} characters), map org.name, or kick, ban or mute followed by a player." );
			return;
		}
		if ( vote.Moderation )
		{
			if ( !Superuser.SettingBool( "votes.moderation" ) )
			{
				Superuser.Refuse( "denied", "Moderation votes are off." );
				return;
			}

			// The result is public, even when a staff member who can see vanished players asks.
			var players = state.Candidates( id ?? SuperuserRankResolver.Console );
			var problem = vote.Resolve( players );
			if ( problem is not null || state.Vanish.IsVanished( vote.Target ) )
			{
				Superuser.Refuse( "invalid", problem ?? "That player isn't available for a vote." );
				return;
			}
			Superuser.Target( vote.Target );
		}
		if ( vote.Kind == "map" )
		{
			if ( SuperuserMapsNet.Find( Scene ) is null )
			{
				Superuser.Refuse( "unsupported", "Map votes need the Maps module." );
				return;
			}
			if ( caller is not null && Superuser.Has( caller, SuperuserMapsModule.ChangePermission ) ) _mapStarter = caller.Id;
		}

		var seconds = (int)Superuser.SettingNumber( "votes.seconds" );
		vote.Open( RealTime.Now, seconds, Superuser.SettingNumber( "votes.ratio" ) );
		_vote = vote;
		Question = vote.Question;
		Yes = 0;
		No = 0;
		Announce( Invitation( seconds ) );
		Superuser.Reply( "Vote opened: " + Question );
	}

	void Cast( Connection caller, bool yes )
	{
		if ( caller is null || !Superuser.Has( caller, SuperuserVotesCommands.Cast ) )
		{
			Superuser.Refuse( "denied", "Only players with votes.cast may vote." );
			return;
		}
		var now = RealTime.Now;
		if ( _vote is null || _vote.Reviewing || now >= _vote.Ends )
		{
			Superuser.Refuse( "nochange", "No vote is open." );
			return;
		}
		if ( !_vote.Cast( SuperuserHostState.PlayerId( caller ), yes, now ) )
		{
			Superuser.Refuse( "nochange", "You already voted." );
			return;
		}

		Yes = _vote.Yes;
		No = _vote.No;
		Superuser.Reply( yes ? "Voted yes." : "Voted no." );
	}

	public void Veto( Connection caller )
	{
		if ( caller is not null && !Superuser.Has( caller, SuperuserVotesCommands.Veto ) )
		{
			Superuser.Refuse( "denied", "You can't veto a vote." );
			return;
		}
		if ( _vote is null || RealTime.Now >= _vote.Ends )
		{
			Superuser.Refuse( "nochange", "No vote is open or awaiting confirmation." );
			return;
		}
		Cancel( "Vote vetoed" );
		Superuser.Reply( "Vote cancelled." );
	}

	void Finish( float now )
	{
		var vote = _vote;
		Question = "";
		var result = $"{vote.Question} ({vote.Yes} yes, {vote.No} no)";
		if ( !vote.Passed || vote.Kind == "poll" )
		{
			Halt();
			Announce( (vote.Passed ? "Vote passed: " : "Vote failed: ") + result );
			return;
		}

		// An authorised map starter already asked for this change. An ordinary player's vote is a request only.
		if ( vote.Kind == "map" && _mapStarter != Guid.Empty )
		{
			var starter = Connection.Find( _mapStarter );
			Halt();
			Announce( "Vote passed: " + result );
			if ( starter is null || !Superuser.Has( starter, SuperuserVotesCommands.Open ) )
				Announce( "Map change cancelled: the starter left or lost permission." );
			else RequestMap( starter, vote.Target );
			return;
		}

		vote.Review( now );
		Announce( $"Vote passed: {result}. Staff have {SuperuserVotesBallot.ReviewSeconds}s to confirm. No action taken yet." );
		foreach ( var player in Connection.All ) Prompt( player );
	}

	bool MayConfirm( Connection player )
	{
		if ( player is null || !Superuser.Has( player, SuperuserVotesCommands.Veto ) ) return false;
		if ( _vote.Kind == "map" ) return Superuser.Has( player, SuperuserMapsModule.ChangePermission );
		var permission = _vote.Kind == "kick" ? SuperuserPermissions.Kick : _vote.Kind == "ban" ? SuperuserPermissions.Ban : SuperuserPermissions.Gag;
		return Superuser.MayAct( player, permission, _vote.Target );
	}

	string Instruction() => $"/confirmvote {_vote.Kind} {_vote.Target}" + (_vote.NeedsLength ? " <length>" : "");

	void Prompt( Connection player )
	{
		if ( MayConfirm( player ) ) Superuser.Notify( player, $"To approve: {Instruction()} or /vetovote to cancel." );
	}

	public void Confirm( Connection caller )
	{
		var now = RealTime.Now;
		if ( _vote is null || !_vote.Reviewing || now >= _vote.Ends || _reviewer != Guid.Empty )
		{
			Superuser.Refuse( "nochange", "No vote is awaiting staff confirmation." );
			return;
		}
		if ( (_vote.Moderation && !Superuser.SettingBool( "votes.moderation" )) || !MayConfirm( caller ) )
		{
			Superuser.Refuse( "denied", "You can't approve this action." );
			return;
		}
		var seconds = Superuser.HasArg( "length" ) ? Superuser.ArgSeconds( "length" ) : -1L;
		if ( !_vote.Approve( now, Superuser.ArgText( "action" ), Superuser.ArgText( "target" ), seconds ) )
		{
			Superuser.Refuse( "invalid", "To approve this request use " + Instruction() );
			return;
		}

		// Run on the next update, outside /confirmvote's invocation and journal transaction.
		if ( _vote.Moderation ) Superuser.Target( _vote.Target );
		_reviewer = caller.Id;
		Superuser.Reply( "Confirmed. The requested action will run with your permissions." );
	}

	void Apply()
	{
		var staff = Connection.Find( _reviewer );
		if ( !MayConfirm( staff ) )
		{
			Cancel( "The reviewer left or lost permission" );
			return;
		}

		var vote = _vote;
		Halt();
		if ( vote.Kind == "map" )
		{
			RequestMap( staff, vote.Target );
			return;
		}

		var host = SuperuserHost.Find( Scene );
		if ( host.State.Vanish.IsVanished( vote.Target ) )
		{
			Announce( "Vote cancelled: the target is unavailable." );
			return;
		}
		var result = SuperuserJson.Parse( Superuser.RunAnswer( staff, vote.ModerationLine() ) );
		var success = SuperuserJson.Text( result, "outcome", 32, "vote" ) == "success";
		Superuser.Notify( staff, SuperuserJson.Text( result, "text", 4096, "vote" ) );
		Announce( (success ? "Staff approved and applied: " : "No action taken: ") + vote.Question );
	}

	void RequestMap( Connection staff, string ident )
	{
		var maps = SuperuserMapsNet.Find( Scene );
		if ( maps is null || maps.Host is null || !Superuser.Has( staff, SuperuserMapsModule.ChangePermission ) )
		{
			Announce( "Map change cancelled: Maps is unavailable or permission was lost." );
			return;
		}
		Announce( $"Requesting {ident} through Maps, subject to the server's map checks." );
		maps.Host.AskChange( maps, staff, ident, 0 );
	}

	string Invitation( int seconds ) => $"Vote ({seconds}s): {Question} — /vote yes or /vote no.";

	public void Tell( Connection player )
	{
		if ( _vote is null || RealTime.Now >= _vote.Ends ) return;
		if ( _vote.Reviewing ) Prompt( player );
		else Superuser.Notify( player, Invitation( (int)Math.Ceiling( _vote.Ends - RealTime.Now ) ) );
	}

	static void Announce( string text )
	{
		foreach ( var player in Connection.All )
			if ( !player.IsDedicatedServer ) Superuser.Notify( player, text );
	}

	public void ModerationOff()
	{
		if ( _vote is not null && _vote.Moderation ) Cancel( "Moderation votes are off" );
	}

	void Cancel( string why )
	{
		var question = _vote.Question;
		Halt();
		Announce( $"{why}: {question}. No action taken." );
	}

	public void Halt()
	{
		_vote = null;
		_mapStarter = Guid.Empty;
		_reviewer = Guid.Empty;
		Question = "";
		Yes = 0;
		No = 0;
	}

	public static SuperuserVotesNet Find( Scene scene )
	{
		if ( scene is null ) return null;
		foreach ( var net in scene.GetAllComponents<SuperuserVotesNet>() )
			if ( !net.GameObject.IsDestroyed ) return net;
		return null;
	}

	public static void Ensure( Scene scene )
	{
		var existing = Find( scene );
		if ( existing is not null )
		{
			existing.Halt();
			return;
		}
		var holder = scene.CreateObject( true );
		holder.Name = "Superuser votes";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved;
		Superuser.Own( holder );
		holder.Components.Create<SuperuserVotesNet>();
		if ( Networking.IsActive ) holder.NetworkSpawn( true, null );
	}
}
