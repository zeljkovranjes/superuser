public static class SBHudTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var banner = new SBHudPacket { Module = "rules", Kind = "banner", Title = "Welcome", Text = "Walk together", Seconds = 12, Value = 60 };
		if ( !banner.Valid() || !SBHudPacket.Plain( "Vote yes / no: 3 of 8", 48 ) ) failures.Add( "An ordinary vote or welcome was refused." );
		foreach ( var text in new List<string> { "", "<b>fake</b>", "https://example.org", "example.org", "user@example.org", "line\nbreak", "fake\u202erank", "bad\ud800", new string( 'x', 241 ) } )
		{
			banner.Text = text;
			if ( banner.Valid() ) failures.Add( "A link, invalid or oversized message reached the HUD." );
		}
		banner.Text = "Walk together";
		var args = new List<SBValue> { new SBValue( "string", "Poll" ), new SBValue( "string", "Change map?" ), new SBValue( "int", "30" ) };
		var poll = SBHudPacket.Project( "survey", "hud.announce", args, Guid.Empty );
		if ( poll is null || poll.Value != -1 || poll.Title != "Poll" || poll.Seconds != 30 ) failures.Add( "A poll without a progress bar was misread." );
		args.Add( new SBValue( "int", "101" ) );
		if ( SBHudPacket.Project( "survey", "hud.announce", args, Guid.Empty ) is not null ) failures.Add( "A poll could draw past its track." );
		args[3] = new SBValue( "int", "0" );
		args[2] = new SBValue( "int", "0" );
		if ( SBHudPacket.Project( "survey", "hud.announce", args, Guid.Empty ) is not null ) failures.Add( "A transient announcement could be pinned forever." );
		var spoof = new SBHudPacket { Module = "role", Kind = "badge", Text = "Guide", Seconds = 5 };
		if ( spoof.Valid() ) failures.Add( "A badge must be bound to a specific live connection." );
		var state = new SBHudState();
		state.Apply( new SBHudPacket { Module = "vital", Kind = "meters", Value = 3 }, 1 );
		state.Apply( new SBHudPacket { Module = "rules", Kind = "meters", Value = 4 }, 1 );
		state.Apply( new SBHudPacket { Module = "rules", Kind = "names", Value = 1 }, 1 );
		state.Apply( banner, 2 );
		state.Apply( new SBHudPacket { Module = "rules", Kind = "notify", Text = "Hello", Seconds = 3 }, 2 );
		state.Apply( new SBHudPacket { Module = "vital", Kind = "notify", Text = "Changed", Seconds = 8 }, 3 );
		state.Expire( 5 );
		if ( state.Options != 15 || state.Notice is null || state.Notice.Text != "Changed" ) failures.Add( "An expired message erased its successor or merged options incorrectly." );
		state.Apply( new SBHudPacket { Module = "rules", Kind = "badge", Text = "Guide", Seconds = 5, Subject = Guid.NewGuid() }, 5 );
		var clearTags = new SBHudPacket { Module = "rules", Kind = "clearTags" };
		state.Apply( clearTags, 5 );
		if ( !clearTags.Valid() || state.Options != 7 || state.Badges.Count != 0 || state.Banner != banner || state.Notice is null )
			failures.Add( "Turning off nametags should revoke names and badges without losing any meters or messages." );
		state.Apply( new SBHudPacket { Module = "rules", Kind = "clear" }, 6 );
		if ( state.Banner is not null || state.Options != 3 || state.Notice is null ) failures.Add( "Disabling one project must remove only its own display state." );
		state.Expire( 11 );
		state.Apply( new SBHudPacket { Module = "vital", Kind = "meters", Value = 0 }, 11 );
		if ( !state.Empty ) failures.Add( "An expired strip or disabled widget left an idle screen behind." );
		if ( SBHudState.Filled( 1, 100 ) != 1 || SBHudState.Filled( 100, 0 ) != 0 || SBHudState.Filled( 0, 10 ) != 0 || SBHudState.Filled( 80, 30 ) != 10 )
			failures.Add( "Meters should preserve one hit point, clamp overflow and omit unknown capacities." );
		Authority( failures );
		return failures;
	}

	static void Authority( List<string> failures )
	{
		var ranks = SuperuserDefaultRanks.Create();
		var admin = "76561198000000011";
		var peer = "76561198000000012";
		var guest = "76561198000000013";
		var moderator = "76561198000000014";
		ranks.Group( "admin" ).Allow( SuperuserPermissions.ModulesManage );
		ranks.AddUser( new SuperuserRankUser( admin ).Join( "admin" ) );
		ranks.AddUser( new SuperuserRankUser( peer ).Join( "admin" ) );
		ranks.AddUser( new SuperuserRankUser( moderator ).Join( "moderator" ) );
		var resolver = new SuperuserRankResolver( ranks, new SuperuserOwners(), SuperuserPermissions.All(), true );
		if ( !SBHudPacket.MayTarget( resolver, admin, guest ) || SBHudPacket.MayTarget( resolver, admin, peer )
			|| SBHudPacket.MayTarget( resolver, moderator, guest ) || SBHudPacket.MayTarget( resolver, SuperuserRankResolver.Console, guest ) )
			failures.Add( "HUD actions require a real authorized caller strictly above the recipient, even on an equal-rank server." );
	}
}
