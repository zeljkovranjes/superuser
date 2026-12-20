/// <summary>
/// The flags CAnticheat raised, oldest first: at most <see cref="MostFlags"/> (the oldest go), and only the newest
/// <see cref="MostWithEvidence"/> keep their evidence bundle (a file each, deleted by the owner when <see cref="Add"/>
/// says so). Pages newest first for the menu and counts per check over a period.
/// Saved in parts: every flag gets the next sequence number, and flags <c>k * PartSize</c> to <c>(k + 1) * PartSize - 1</c>
/// make part k ({"kind":"canticheat-flags","schema":2,"part":k,"flags":[…]}), so a new flag rewrites only the newest
/// part. Reviews and replay expiry mark their own part dirty. Ordinary evidence is worked out again on reading (the newest
/// <see cref="MostWithEvidence"/> that had it), so evidence expiring never rewrites an old part.
/// </summary>
public sealed class CAnticheatFlagLog
{
	public const int MostFlags = 1000;
	public const int MostWithEvidence = 150;
	public const int PartSize = 50;
	/// <summary>Parts a full log spans (it may start part-way into the oldest).</summary>
	public const int MostParts = MostFlags / PartSize + 1;
	public const int Schema = 2;
	public const string Kind = "canticheat-flags";
	// A full part of escaped Unicode reasons, failures, reviewers and notes must still read back.
	const int MostPartText = SuperuserModuleData.MaximumLength;
	// 256 module files in all: leave room for 150 bundles, 21 log parts, settings, weapons and pending writes.
	public const int MostClips = 64;
	public int ClipLimit { get; set; } = 48;
	public const long ClipLifetime = 7L * 86400L;
	List<CAnticheatFlag> _clips = new List<CAnticheatFlag>();

	List<CAnticheatFlag> _flags = new List<CAnticheatFlag>();
	HashSet<long> _dirty = new HashSet<long>();
	long _nextSeq;
	// Parts older than this were deleted (or never written): nothing to delete below it
	long _cleanBelow;
	// Parts that couldn't be read: never offered for deletion (their owner moves them to superuser/damaged/ or leaves them)
	HashSet<long> _leftOut = new HashSet<long>();
	// Of those, the well-formed parts of another schema (a newer version's): left where they are, never moved
	HashSet<long> _inPlace = new HashSet<long>();

	public int Count => _flags.Count;

	/// <summary>Adds a flag (numbering it); returns the id of the flag whose evidence goes now (delete its file), or null.</summary>
	public string Add( CAnticheatFlag flag )
	{
		if ( flag is null ) return null;
		flag.Seq = _nextSeq++;
		_flags.Add( flag );
		_dirty.Add( flag.Seq / PartSize );
		string expired = null;
		if ( _flags.Count > MostFlags )
		{
			if ( _flags[0].HasEvidence ) expired = _flags[0].Id;
			_flags.RemoveAt( 0 );
		}

		var old = _flags.Count - MostWithEvidence - 1;
		if ( old < 0 || !_flags[old].HasEvidence ) return expired;
		_flags[old].HasEvidence = false;
		return _flags[old].Id;
	}

	/// <summary>Newest first, including manual recordings. Only for authorized investigation queries.</summary>
	public CAnticheatFlag Recent( int index ) => _flags[_flags.Count - 1 - index];

	public static bool IsClipId( string id )
	{
		if ( id is null || id.Length != 16 || id[0] != 'c' ) return false;
		for ( int i = 1; i < id.Length; i++ )
			if ( (id[i] < '0' || id[i] > '9') && (id[i] < 'a' || id[i] > 'f') ) return false;
		return true;
	}

	/// <summary>Links a successfully written recording to the just-added flag.</summary>
	public void AttachClip( CAnticheatFlag flag, string id )
	{
		flag.ClipId = id;
		_clips.Add( flag );
		_dirty.Add( flag.Seq / PartSize );
	}

	public CAnticheatFlag Clip( string id, long now )
	{
		if ( !IsClipId( id ) ) return null;
		for ( int i = _clips.Count - 1; i >= 0; i-- )
			if ( _clips[i].ClipId == id && _clips[i].At > now - ClipLifetime ) return _clips[i];
		return null;
	}

	/// <summary>Drop links when their flag rolls off, the recording ages out, or newer clips need room.
	/// Returns the file ids to delete, null when nothing expired. Held hints need not be in time order.</summary>
	public List<string> ExpireClips( long now )
	{
		List<string> gone = null;
		var kept = 0;
		for ( int i = _clips.Count - 1; i >= 0; i-- )
		{
			var flag = _clips[i];
			var rolledOff = flag.Seq < _flags[0].Seq;
			if ( !rolledOff && flag.At > now - ClipLifetime && ++kept <= ClipLimit ) continue;
			if ( gone is null ) gone = new List<string>();
			gone.Add( flag.ClipId );
			flag.ClipId = "";
			_clips.RemoveAt( i );
			if ( !rolledOff ) _dirty.Add( flag.Seq / PartSize );
		}

		return gone;
	}

	/// <summary>At startup forget missing recordings and sweep orphans only when every part was read.</summary>
	public List<string> StaleClips( HashSet<string> files )
	{
		var stale = new List<string>();
		for ( int i = _clips.Count - 1; i >= 0; i-- )
		{
			var flag = _clips[i];
			if ( files.Remove( flag.ClipId ) ) continue;
			flag.ClipId = "";
			_clips.RemoveAt( i );
			_dirty.Add( flag.Seq / PartSize );
		}

		if ( _leftOut.Count == 0 ) stale.AddRange( files );
		return stale;
	}

	public void LinkBan( string flagId, string steamId, string banId )
	{
		var flag = Find( flagId );
		if ( flag is null || flag.SteamId != steamId || flag.DryRun || flag.Failed != "" || flag.Manual ) return;
		flag.BanId = banId;
		_dirty.Add( flag.Seq / PartSize );
	}

	/// <summary>A missing note keeps the previous text. An explicitly empty note removes it.</summary>
	public bool SetReview( CAnticheatFlag flag, string status, string note, string reviewer )
	{
		if ( flag is null || !CAnticheatFlag.IsReview( status ) || (note is not null && note.Length > CAnticheatFlag.MostNote) ) return false;
		flag.Review = status;
		if ( note is not null ) flag.Note = note.Trim();
		flag.Reviewer = reviewer;
		_dirty.Add( flag.Seq / PartSize );
		return true;
	}

	// ---- Saving in parts

	/// <summary>Whether any part changed since it was last saved (asked every frame: no list made).</summary>
	public bool IsDirty => _dirty.Count > 0;

	/// <summary>The parts changed since they were last saved, oldest first.</summary>
	public List<long> DirtyParts()
	{
		var parts = new List<long>( _dirty );
		parts.Sort();
		return parts;
	}

	/// <summary>Part <paramref name="part"/> was saved.</summary>
	public void Saved( long part )
	{
		_dirty.Remove( part );
	}

	/// <summary>
	/// The part numbers whose flags have all gone (their files can be deleted); <see cref="Deleted"/> each. A part that
	/// couldn't be read is never among them.
	/// </summary>
	public List<long> ObsoleteParts()
	{
		var parts = new List<long>();
		var oldest = _flags.Count == 0 ? _nextSeq / PartSize : _flags[0].Seq / PartSize;
		for ( var part = Math.Max( _cleanBelow, oldest - MostParts ); part < oldest; part++ )
			if ( !_leftOut.Contains( part ) ) parts.Add( part );
		return parts;
	}

	/// <summary>The part numbers that couldn't be read when the log was, oldest first.</summary>
	public List<long> LeftOut()
	{
		var parts = new List<long>( _leftOut );
		parts.Sort();
		return parts;
	}

	/// <summary>Whether a left-out part may be moved to the damaged folder: it is damaged, not a well-formed part of another schema.</summary>
	public bool Movable( long part ) => _leftOut.Contains( part ) && !_inPlace.Contains( part );

	/// <summary>
	/// Of the evidence file ids on disk, those no flag keeps (to delete). None while any part is left out: its flags'
	/// evidence must outlive it until it is read again or recovered.
	/// </summary>
	public List<string> StaleEvidence( List<string> ids )
	{
		var stale = new List<string>();
		if ( _leftOut.Count > 0 ) return stale;
		var keep = WithEvidence();
		for ( int i = 0; i < ids.Count; i++ )
			if ( !keep.Contains( ids[i] ) ) stale.Add( ids[i] );
		return stale;
	}

	/// <summary>Part <paramref name="part"/>'s file was deleted.</summary>
	public void Deleted( long part )
	{
		if ( part >= _cleanBelow ) _cleanBelow = part + 1;
	}

	/// <summary>Part <paramref name="part"/> as saved: its flags still in the log.</summary>
	public string Part( long part )
	{
		var flags = new JsonArray();
		for ( int i = 0; i < _flags.Count; i++ )
			if ( _flags[i].Seq / PartSize == part ) flags.Add( _flags[i].SavedRow() );
		var root = new JsonObject();
		root["kind"] = JsonValue.Create( Kind );
		root["schema"] = JsonValue.Create( Schema );
		root["part"] = JsonValue.Create( part );
		root["flags"] = flags;
		return root.ToJsonString();
	}

	/// <summary>
	/// Reads saved parts (any order): <paramref name="parts"/>[i] is the text of part <paramref name="numbers"/>[i], null
	/// when its file couldn't be read (its owner says why). A part this version can't read (damaged, or from a newer
	/// version) is left out, said why in <paramref name="problems"/>, and listed by <see cref="LeftOut"/> (never deleted
	/// as obsolete); the others are kept. Keeps the newest <see cref="MostFlags"/>, and evidence only on the newest
	/// <see cref="MostWithEvidence"/> that had it. New flags are numbered after <paramref name="highestPart"/> (the
	/// highest part number on disk, -1 for none), so no part left out is overwritten.
	/// </summary>
	public static CAnticheatFlagLog Read( List<string> parts, List<long> numbers, long highestPart, List<string> problems )
	{
		var flags = new List<CAnticheatFlag>();
		var leftOut = new HashSet<long>();
		var inPlace = new HashSet<long>();
		for ( int p = 0; p < parts.Count && p < MostParts * 2; p++ )
		{
			try
			{
				if ( parts[p] is null ) leftOut.Add( numbers[p] );
				else
				{
					var other = ReadPart( parts[p], flags );
					if ( other is not null )
					{
						leftOut.Add( numbers[p] );
						inPlace.Add( numbers[p] );
						if ( problems is not null ) problems.Add( other );
					}
				}
			}
			catch ( Exception e )
			{
				leftOut.Add( numbers[p] );
				if ( problems is not null ) problems.Add( e.Message );
			}
		}

		flags.Sort( ( a, b ) => a.Seq.CompareTo( b.Seq ) );
		var log = new CAnticheatFlagLog();
		log._leftOut = leftOut;
		log._inPlace = inPlace;
		var first = Math.Max( 0, flags.Count - MostFlags );
		var withEvidence = 0;
		for ( int i = flags.Count - 1; i >= first; i-- )
		{
			if ( flags[i].HasEvidence && ++withEvidence > MostWithEvidence ) flags[i].HasEvidence = false;
		}

		for ( int i = first; i < flags.Count; i++ )
		{
			log._flags.Add( flags[i] );
			if ( flags[i].ClipId != "" ) log._clips.Add( flags[i] );
		}
		log._nextSeq = flags.Count == 0 ? 0 : flags[flags.Count - 1].Seq + 1;
		if ( highestPart >= 0 && log._nextSeq < (highestPart + 1) * PartSize && (problems is null || problems.Count > 0) ) log._nextSeq = (highestPart + 1) * PartSize;
		log._cleanBelow = log._flags.Count == 0 ? log._nextSeq / PartSize : log._flags[0].Seq / PartSize - MostParts;
		if ( log._cleanBelow < 0 ) log._cleanBelow = 0;
		return log;
	}

	// Reads a part into flags; throws when it is damaged, returns why when it is a well-formed part of another schema
	// (a newer version's: left out but never moved), null when read
	static string ReadPart( string text, List<CAnticheatFlag> flags )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > MostPartText ) throw new Exception( "A flag log part is empty or too large." );
		var root = JsonNode.Parse( text ) as JsonObject;
		if ( root is null || root["kind"] is null || root["kind"].GetValue<string>() != Kind ) throw new Exception( "This isn't a CAnticheat flag log part." );
		var schema = root["schema"].GetValue<int>();
		if ( schema != Schema ) return $"The flag log has schema {schema}; this version reads {Schema}.";
		var part = root["part"].GetValue<long>();
		var list = root["flags"] as JsonArray;
		if ( list is null || list.Count > PartSize ) throw new Exception( $"Part {part} of the flag log is missing its list or too long." );
		// All of a part or none of it
		var read = new List<CAnticheatFlag>();
		for ( int i = 0; i < list.Count; i++ )
		{
			var item = list[i] as JsonObject;
			if ( item is null ) throw new Exception( $"Part {part}, flag {i + 1} isn't an object." );
			var flag = CAnticheatFlag.Read( item, $"Part {part}, flag {i + 1}" );
			if ( flag.Seq / PartSize != part ) throw new Exception( $"Part {part}, flag {i + 1} belongs to another part." );
			read.Add( flag );
		}

		flags.AddRange( read );
		return null;
	}

	// ---- Reading for the menu

	/// <summary>The ids of the flags that keep evidence (to clear evidence files left behind).</summary>
	public HashSet<string> WithEvidence()
	{
		var ids = new HashSet<string>();
		for ( int i = 0; i < _flags.Count; i++ )
			if ( _flags[i].HasEvidence ) ids.Add( _flags[i].Id );
		return ids;
	}

	public CAnticheatFlag Find( string id )
	{
		for ( int i = _flags.Count - 1; i >= 0; i-- )
			if ( _flags[i].Id == id ) return _flags[i];
		return null;
	}

	/// <summary>Records why the kick or ban a flag decided didn't happen; false when the flag is gone.</summary>
	public bool Fail( string id, string why )
	{
		var flag = Find( id );
		if ( flag is null ) return false;
		var text = why ?? "";
		flag.Failed = text.Length > CAnticheatFlag.MostReason ? text.Substring( 0, CAnticheatFlag.MostReason ) : text;
		_dirty.Add( flag.Seq / PartSize );
		return true;
	}

	/// <summary>Flags of a check ("" any) against a player ("" anyone) since <paramref name="since"/>.</summary>
	public int CountSince( string check, string steamId, long since )
	{
		var count = 0;
		for ( int i = _flags.Count - 1; i >= 0 && _flags[i].At >= since; i-- )
			if ( Matches( _flags[i], check, steamId, "" ) ) count++;
		return count;
	}

	/// <summary>The newest flag of a check ("" any), or null.</summary>
	public CAnticheatFlag Last( string check )
	{
		for ( int i = _flags.Count - 1; i >= 0; i-- )
			if ( !_flags[i].Manual && (check == "" || _flags[i].Check == check) ) return _flags[i];
		return null;
	}

	/// <summary>
	/// Page <paramref name="page"/> (from 0) of <paramref name="size"/> flags, newest first, of a check ("" any) against
	/// a player ("" anyone) whose name, Steam ID or reason holds <paramref name="search"/> (lower case, "" all); the
	/// matching total goes in <paramref name="total"/>[0].
	/// </summary>
	public List<CAnticheatFlag> Page( string check, string steamId, string search, int page, int size, int[] total )
		=> PageWithSummary( check, steamId, search, page, size, total, null );

	/// <summary>Optionally summarize all matches while counting. A held hint can arrive after a newer detection.
	/// Flags store the decision and strikes, not the suspicion score at the time of detection.</summary>
	public List<CAnticheatFlag> PageWithSummary( string check, string steamId, string search, int page, int size, int[] total, JsonObject summary )
	{
		var items = new List<CAnticheatFlag>();
		var skip = Math.Max( 0, page ) * size;
		var matched = 0;
		long lastAt = 0;
		var highest = -1;
		CAnticheatFlag strongest = null;
		for ( int i = _flags.Count - 1; i >= 0; i-- )
		{
			var flag = _flags[i];
			if ( !Matches( flag, check, steamId, search ) ) continue;
			if ( matched >= skip && items.Count < size ) items.Add( flag );
			matched++;
			if ( summary is null ) continue;
			lastAt = Math.Max( lastAt, flag.At );
			var rank = CAnticheatActions.Rank( flag.Action );
			if ( rank <= highest ) continue;
			highest = rank;
			strongest = flag;
		}

		if ( total is not null && total.Length > 0 ) total[0] = matched;
		if ( strongest is not null )
		{
			summary["lastAt"] = JsonValue.Create( lastAt );
			summary["severity"] = JsonValue.Create( CAnticheatActions.Title( strongest.Action ) );
			summary["dryRun"] = JsonValue.Create( strongest.DryRun );
			summary["failed"] = JsonValue.Create( strongest.Failed != "" );
		}
		return items;
	}

	static bool Matches( CAnticheatFlag flag, string check, string steamId, string search )
	{
		if ( flag.Manual ) return false;
		if ( check != "" && flag.Check != check ) return false;
		if ( steamId != "" && flag.SteamId != steamId ) return false;
		if ( search == "" ) return true;
		return flag.Name.ToLowerInvariant().Contains( search ) || flag.SteamId.Contains( search ) || flag.Reason.ToLowerInvariant().Contains( search );
	}
}
