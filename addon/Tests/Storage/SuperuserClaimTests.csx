/// <summary>Owner release must survive a journal replay without guessing who claimed an older server.</summary>
public static class SuperuserClaimTests
{
	const string Claimant = "76561199000000009";
	const string Peer = "76561199000000001";
	const long Now = 1796472000;

	public static List<string> Run()
	{
		var failures = new List<string>();
		var data = new SuperuserData();
		var store = new SuperuserMemoryStore();
		for ( int i = 0; i < 50 && !data.Step( store, Now ); i++ ) { }
		var change = SuperuserJournalChange.Read( SuperuserJournalChange.Claim( Claimant ).Write(), "claim" );
		data.Owners.Add( Peer );
		if ( change.Check( data, Now ) is null ) failures.Add( "An outsider could take over an older server." );
		data.Owners.Add( Claimant );
		var legacy = SuperuserOwnersFormat.Read( SuperuserJson.Parse( "{\"owners\":[\"76561199000000009\",\"76561199000000001\"]}" ) );
		if ( !legacy.Contains( Peer ) || !legacy.Contains( Claimant ) ) failures.Add( "Lost an existing owner during upgrade." );
		if ( legacy.CanRelease( Peer, Claimant ) || legacy.CanRelease( Claimant, Peer ) ) failures.Add( "Legacy owner order granted privileges." );
		if ( change.Check( data, Now ) is not null || change.Apply( data, Now ) is not null || change.Apply( data, Now ) is not null )
			failures.Add( "Confirming an existing owner's claim didn't replay cleanly." );
		var saved = SuperuserOwnersFormat.Read( SuperuserOwnersFormat.Write( data.Owners ) );
		if ( !saved.CanRelease( Claimant, Peer ) || saved.CanRelease( Peer, Claimant ) || saved.CanRelease( Claimant, Claimant )
			|| SuperuserJournalChange.Claim( Peer ).Check( data, Now ) is null ) failures.Add( "A peer can take over or the claimant can't release a peer." );
		var resolver = new SuperuserRankResolver( data.Ranks, saved, SuperuserPermissions.All(), true );
		if ( resolver.MayAct( Claimant, SuperuserPermissions.Kick, Peer ).IsAllowed ) failures.Add( "The claimant can punish an owner directly." );
		var demote = SuperuserJournalChange.Rank( Peer, SuperuserRanks.PlayerGroup );
		if ( demote.Check( data, Now ) is not null || demote.Apply( data, Now ) is not null || data.Owners.Contains( Peer )
			|| SuperuserJournalChange.Rank( Claimant, SuperuserRanks.PlayerGroup ).Check( data, Now ) is null ) failures.Add( "Saved owner removal must protect the last owner." );
		return failures;
	}
}
