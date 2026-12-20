/// <summary>
/// Owners' rank edits: a definition that would break the ranks (a cycle) is refused and changes nothing, a journaled
/// edit replays once after a crash, and a group still in use can't be deleted.
/// </summary>
public static class SuperuserRankEditTests
{
	const long Noon = 1796472000;
	const string Player = "76561199000000002";

	public static List<string> Run()
	{
		var failures = new List<string>();
		var store = new SuperuserMemoryStore();
		var data = Load( store );
		var cycle = SuperuserRankEdit.Of( data.Ranks.Group( SuperuserRanks.PlayerGroup ) ).WithParents( new List<string> { "admin" } );
		var refused = SuperuserJournalChange.Edit( cycle ).Check( data, Noon );
		Check( failures, "a cycle is refused and the ranks stay as they were", refused is not null && data.Ranks.Group( SuperuserRanks.PlayerGroup ).Parents().Count == 0
			&& data.Ranks.Validate() is null );

		var journal = new SuperuserJournal();
		journal.Open( store, 1764950400 );
		var helper = SuperuserJournalChange.Edit( SuperuserRankEdit.Define( "helper", 5, new List<string> { SuperuserRanks.PlayerGroup }, new List<string>(), new List<string>() )
			.Allow( SuperuserPermissions.Warn ) );
		var grant = SuperuserJournalChange.Edit( SuperuserRankEdit.Grant( Player, SuperuserPermissions.Kick, SuperuserPermissionEffect.Deny ) );
		var written = helper.Check( data, Noon ) is null && journal.Commit( store, helper ) is null && helper.Apply( data, Noon ) is null
			&& journal.Commit( store, grant ) is null && grant.Apply( data, Noon ) is null;
		var after = Replayed( store );
		var group = after.Ranks.Group( "helper" );
		Check( failures, "a journaled group and direct deny survive a crash", written && group is not null && group.Immunity == 5
			&& group.Permissions.Effect( SuperuserPermissions.Warn ) == SuperuserPermissionEffect.Allow
			&& after.Ranks.User( Player ).Permissions.Effect( SuperuserPermissions.Kick ) == SuperuserPermissionEffect.Deny );
		Check( failures, "replaying twice changes nothing more", Replayed( store ).Ranks.Groups().Count == after.Ranks.Groups().Count );

		var rank = SuperuserJournalChange.Rank( Player, "helper" );
		rank.Apply( data, Noon );
		Check( failures, "a rank players still hold can't be deleted", SuperuserJournalChange.Edit( SuperuserRankEdit.Delete( "helper" ) ).Check( data, Noon ) is not null );
		Appearance( failures );
		CopyAndRestore( failures );
		Refusals( failures );
		return failures;
	}

	static bool Commit( SuperuserStore store, SuperuserJournal journal, SuperuserData data, SuperuserRankEdit edit )
	{
		var change = SuperuserJournalChange.Edit( edit );
		return change.Check( data, Noon ) is null && journal.Commit( store, change ) is null && change.Apply( data, Noon ) is null;
	}

	static void Appearance( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var data = Load( store );
		var journal = new SuperuserJournal();
		journal.Open( store, Noon );
		var legacy = SuperuserJson.Parse( "{\"type\":\"group\",\"id\":\"helper\",\"delete\":0,\"immunity\":3,\"parents\":[\"player\"],\"allowed\":[],\"denied\":[]}" );
		var old = SuperuserRankEdit.Read( legacy, "old rank edit" );
		var added = old.Apply( data ) is null;
		var helper = data.Ranks.Group( "helper" );
		Check( failures, "legacy definitions still load without appearance", added && helper.DisplayName == "" && helper.ColorHex == "" );
		var title = "L'équipe  \"A\" \\ 管理";
		var moderator = data.Ranks.Group( "moderator" );
		var revision = data.Ranks.Revision;
		var appearance = SuperuserRankEdit.Of( moderator ).WithDisplayName( title ).WithColorHex( "#B07f1C" );
		Check( failures, "preflight never edits a live group or invalidates the revision", appearance.Check( data ) is null
			&& moderator.DisplayName == "" && data.Ranks.Revision == revision );
		var changed = Commit( store, journal, data, appearance );
		Check( failures, "a display edit advances the revision and leaves references intact", changed && data.Ranks.Revision > revision
			&& data.Ranks.Group( "moderator" ) == moderator && data.Ranks.Ancestors( "admin" ).Contains( "moderator" ) );
		changed = changed && Commit( store, journal, data, SuperuserRankEdit.Of( moderator ).WithImmunity( 19 )
			.WithParents( new List<string> { "player" } ).Allow( "test.add" ).Deny( "test.old" ).Unset( "test.add" ) );
		var recovered = Replayed( store ).Ranks.Group( "moderator" );
		Check( failures, "quotes, spaces and canonical color survive other edits and crash replay", changed
			&& recovered.DisplayName == title && recovered.ColorHex == "#b07f1c" && recovered.Immunity == 19
			&& recovered.Permissions.Effect( "test.old" ) == SuperuserPermissionEffect.Deny );
		for ( var step = 0; step < 40 && data.IsDirty; step++ ) data.SaveNext( store, Noon );
		var loaded = Load( store );
		var saved = loaded.Ranks.Group( "moderator" );
		Check( failures, "a sharded save reloads old and new groups", !data.IsDirty && saved.DisplayName == title && saved.ColorHex == "#b07f1c"
			&& loaded.Ranks.Group( "helper" ).DisplayName == "" );
		var cleared = Commit( store, journal, loaded, SuperuserRankEdit.Of( saved ).WithDisplayName( "" ).WithColorHex( "" ) );
		var reset = Replayed( store ).Ranks.Group( "moderator" );
		Check( failures, "clearing appearance survives replay over a named rank", cleared && reset.DisplayName == "" && reset.ColorHex == "" && reset.Immunity == 19 );
	}

	static void CopyAndRestore( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var data = Load( store );
		var journal = new SuperuserJournal();
		journal.Open( store, Noon );
		var source = data.Ranks.Group( "moderator" );
		var ban = SuperuserModerationKind.Ban;
		var gag = SuperuserModerationKind.VoiceGag;
		var limits = data.Punishment.Limits;
		var prepared = SuperuserJournalChange.Rank( Player, "moderator" ).Apply( data, Noon ) is null
			&& SuperuserRankEdit.Of( source ).WithDisplayName( "First" ).WithColorHex( "#19a4ff" ).WithImmunity( 14 )
				.Allow( "module.edit" ).Deny( "module.delete" ).Apply( data ) is null
			&& SuperuserRankEdit.Limit( source.Id, ban, "3h" ).Apply( data ) is null && SuperuserRankEdit.Limit( source.Id, gag, "7m" ).Apply( data ) is null;
		var copied = Commit( store, journal, data, SuperuserRankEdit.Duplicate( data, "second", source.Id ) );
		var copy = data.Ranks.Group( "second" );
		Check( failures, "copy has its own title, no members and both direct permission effects", prepared && copied
			&& copy.DisplayName == "" && copy.ColorHex == "#19a4ff" && copy.Immunity == 14 && copy.Parents().SequenceEqual( source.Parents() )
			&& copy.Permissions.Effect( "module.edit" ) == SuperuserPermissionEffect.Allow
			&& copy.Permissions.Effect( "module.delete" ) == SuperuserPermissionEffect.Deny
			&& data.Ranks.User( Player ).Groups().SequenceEqual( new List<string> { "moderator" } ) );
		// Only the copy was journaled: replay can't read any of those custom values from the source.
		var replayed = Replayed( store );
		Check( failures, "one journal change restores the captured definition and both limits", replayed.Ranks.Group( "second" ).ColorHex == "#19a4ff"
			&& replayed.Ranks.Group( "second" ).Permissions.Effect( "module.delete" ) == SuperuserPermissionEffect.Deny
			&& replayed.Punishment.Limits.Limit( "second", ban ).Text() == "3h" && replayed.Punishment.Limits.Limit( "second", gag ).Text() == "7m" );
		var changed = Commit( store, journal, data, SuperuserRankEdit.Of( copy ).WithDisplayName( "Second" ).WithParents( new List<string>() ).Unset( "module.edit" ) )
			&& Commit( store, journal, data, SuperuserRankEdit.Limit( "second", gag, "1h" ) );
		Check( failures, "editing the copy doesn't edit the source", changed && source.DisplayName == "First" && source.Parents().Contains( "player" )
			&& source.Permissions.Effect( "module.edit" ) == SuperuserPermissionEffect.Allow && limits.Limit( source.Id, gag ).Text() == "7m" );
		var undo = SuperuserRankEdit.Snapshot( copy, limits );
		var deleted = Commit( store, journal, data, SuperuserRankEdit.Delete( "second" ) );
		Check( failures, "delete doesn't leave limits for a future rank with the same id", deleted && data.Ranks.Group( "second" ) is null
			&& limits.Limit( "second", ban ) is null && limits.Limit( "second", gag ) is null );
		var restored = Commit( store, journal, data, undo );
		for ( var step = 0; step < 40 && data.IsDirty; step++ ) data.SaveNext( store, Noon );
		var saved = Load( store );
		var back = saved.Ranks.Group( "second" );
		Check( failures, "undo restores appearance, direct entries and limits across both documents", restored && !data.IsDirty && back.DisplayName == "Second"
			&& back.ColorHex == "#19a4ff" && back.Parents().Count == 0 && back.Permissions.Effect( "module.edit" ) == SuperuserPermissionEffect.Unset
			&& saved.Punishment.Limits.Limit( "second", ban ).Text() == "3h" && saved.Punishment.Limits.Limit( "second", gag ).Text() == "1h" );
		var again = Replayed( store );
		Check( failures, "replay over a saved restore doesn't apply later source edits or lose the restored limits", again.Ranks.Group( "second" ).DisplayName == "Second"
			&& again.Punishment.Limits.Limit( "second", gag ).Text() == "1h" );
	}

	static void Refusals( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var data = Load( store );
		var current = SuperuserRankEdit.Of( data.Ranks.Group( "admin" ) );
		var revision = data.Ranks.Revision;
		var longest = new string( 'a', SuperuserGroup.MaximumDisplayNameLength );
		Check( failures, "reject an oversized, blank or multiline title and malformed colors before mutation",
			current.WithDisplayName( longest ).Check( data ) is null && current.WithDisplayName( longest + "a" ).Check( data ) is not null
			&& current.WithDisplayName( "   " ).Check( data ) is not null && current.WithDisplayName( "mod\nowner" ).Check( data ) is not null
			&& current.WithColorHex( "#abcd" ).Check( data ) is not null && current.WithColorHex( "#fff00z" ).Check( data ) is not null
			&& current.WithImmunity( 1 ).WithColorHex( "#aabbccff" ).Apply( data ) is not null && data.Ranks.Revision == revision );
		Check( failures, "missing and owner sources can't be copied", SuperuserRankEdit.Duplicate( data, "bad", "owner" ) is null
			&& SuperuserRankEdit.Duplicate( data, "bad", "unknown" ) is null );
		foreach ( var id in new[] { "owner", "player", "console", "admin", "moderator", "bad id" } )
		{
			var copy = SuperuserRankEdit.Duplicate( data, id, "moderator" );
			Check( failures, "invalid or occupied target refused: " + id, copy.Check( data ) is not null && copy.Apply( data ) is not null
				&& data.Ranks.Revision == revision && data.Ranks.Group( "admin" ).Immunity == 50 );
		}

		var limits = data.Punishment.Limits;
		var length = SuperuserDuration.Parse( "1m" );
		var spare = SuperuserRankLimits.MaximumLimits - limits.Count - 1;
		for ( var i = 0; i < spare; i++ ) limits.Set( "limit" + i, SuperuserModerationKind.Ban, length );
		var full = SuperuserRankEdit.Duplicate( data, "helper", "moderator" );
		Check( failures, "one free limit slot cannot leave half a duplicate", full.Check( data ) is not null && full.Apply( data ) is not null
			&& data.Ranks.Group( "helper" ) is null && limits.Limit( "helper", SuperuserModerationKind.Ban ) is null && data.Ranks.Revision == revision );
		store.Write( "superuser/punishment.a.json", "{\"kind\":\"punishment\",\"schema\":99,\"generation\":9,\"data\":{}}" );
		var blocked = Load( store );
		Check( failures, "read-only limits block duplication but not ordinary display edits",
			SuperuserRankEdit.Duplicate( blocked, "helper", "moderator" ).Check( blocked ) is not null
			&& SuperuserRankEdit.Of( blocked.Ranks.Group( "admin" ) ).WithDisplayName( "Staff" ).Check( blocked ) is null );
	}

	static SuperuserData Replayed( SuperuserStore store )
	{
		var data = Load( store );
		var journal = new SuperuserJournal();
		journal.Open( store, 1764950400 );
		for ( var call = 0; call < 20 && !journal.Replay( store, data, Noon ); call++ ) { }
		return data;
	}

	static SuperuserData Load( SuperuserStore store )
	{
		var data = new SuperuserData();
		for ( var frame = 0; frame < 50 && !data.Step( store, Noon ); frame++ ) { }
		return data;
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "RankEdit: " + what );
	}
}
