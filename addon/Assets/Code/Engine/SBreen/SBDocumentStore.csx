/// <summary>Per-instance authority. Staged activation only reads; edits require the live instance and
/// current workbench grant. No delayed flush can write after discard, disable, uninstall or replacement.</summary>
public sealed class SBDocumentStore
{
	SBInstance _script;
	SBDesignBook _book;
	string _file, _surface, _permission;
	int _settings = -1;
	string _style, _provider = "";
	int _metadata;
	Dictionary<Guid, int> _editors = new Dictionary<Guid, int>();
	Dictionary<Guid, int> _choiceRevisions = new Dictionary<Guid, int>();
	SuperuserRankResolver _authority;
	int _titles = -1;
	string _choiceText;
	List<string> _choices;
	int _choiceRevision;
	Dictionary<Guid, SBDesignLane> _lanes = new Dictionary<Guid, SBDesignLane>();
	SBDesignPublication _publication;
	List<string> _list;
	int _listRevision = -1, _listMaximum, _listMetadata;
	Dictionary<Guid, SBDesignTransfer> _incoming = new Dictionary<Guid, SBDesignTransfer>();
	SBWindowLimit _writes = new SBWindowLimit( 8, 5 );
	SBWindowLimit _publishes = new SBWindowLimit( 2, 5 );
	public SBDesign Active => _book.Current;
	public SBDesignMetadata Metadata => _book.Metadata;
	public int Generation => _book.Published;
	public Dictionary<string, SBDesign> Links => _book.Links;

	public SBDocumentStore( SBInstance script )
	{
		_script = script;
		_file = SBDesignBook.File( script.Registry );
		_book = new SBDesignBook( script.Program.Gui.Designs );
		if ( script.Program.Capabilities.Contains( "gui.chatPreview" ) )
			_book.Remember = change => SBChatText.Remember( change.Metadata, change.Before, change.Published );
		foreach ( var view in script.Program.Ui )
		{
			if ( view.Kind != "ui.workbench" ) continue;
			var wire = new SBViewWire { Spec = view };
			_surface = wire.Arg( "surface", 0, "" );
			_permission = wire.Arg( "perm", -1, "" );
			if ( !SBWorkbenchRules.Panel( script.Program, _surface, _permission ) ) throw new Exception( "The workbench requires a matching protected panel." );
			break;
		}
	}

	public void Validate()
	{
		_book.Quota = _script.Data.Quota;
		_book.Load( _script.State.ReadModuleData( _script.Program.Id, _file ) );
		Settings( null );
	}

	void Settings( SBHub hub )
	{
		if ( Active is not null || _settings == _script.State.Settings.Version || !_script.Program.Capabilities.Contains( "gui.chatPreview" ) ) return;
		var values = new Dictionary<string, string>();
		SBChatDesign.Seed( _script, values );
		var changed = _book.Seed( values );
		_settings = _script.State.Settings.Version;
		if ( !changed || _publication is null ) return;
		_publication = new SBDesignPublication( _book, _publication, text => SBHub.Pieces( text ) );
		foreach ( var lane in _lanes.Values )
		{
			lane.Publish( _publication );
			hub.Documents.Schedule( lane );
		}
	}

	string Provider( SBHub hub )
	{
		if ( !_script.Program.Capabilities.Contains( "gui.chatPreview" ) ) return "";
		var style = SuperuserHost.Find( hub.Scene )?.ChatboxStyle;
		if ( style == _style ) return _provider;
		_style = style;
		var json = string.IsNullOrEmpty( style ) ? null : SuperuserJson.Parse( style );
		var next = json is not null && json.ContainsKey( "provider" ) ? SuperuserJson.Text( json, "provider", 48, "chat" ) : "";
		if ( next != _provider ) _metadata++;
		_provider = next;
		return _provider;
	}

	bool Editor( Connection player, string actor, Guid version )
	{
		var state = _script.State;
		return _surface is not null && version != Guid.Empty && actor is not null && state.IsReady && !state.IsMigrated && !_script.Starting && !_script.Failed
			&& state.FindPlayer( actor ) == player && !state.Vanish.IsVanished( actor ) && SBOverrides.Allowed( state, "hud" ) && SBOverrides.Allowed( state, "client_input" )
			&& state.Has( actor, _permission ) && _script.Gui is not null && _script.Gui.Current( player, actor, _surface, version );
	}

	static List<string> Parts( string text )
	{
		if ( text is null ) return null;
		var pieces = SBHub.Pieces( text );
		var id = Guid.NewGuid().ToString( "N" );
		for ( int i = 0; i < pieces.Count; i++ ) pieces[i] = id + pieces[i];
		return pieces;
	}

	void Emit( SBHub hub, Connection player, Guid version, SBDesignMessage message )
	{
		var module = _script.Program.Id;
		var parts = message.Parts;
		var i = message.Index;
		if ( player == Connection.Local ) hub.Gui.DesignPart( module, version, i, parts.Count, parts[i] );
		else using ( Rpc.FilterInclude( player ) ) hub.DesignPart( module, version, i, parts.Count, parts[i] );
	}

	bool Current( Connection player, string actor, Guid version, bool editor )
	{
		if ( _script.Gui is null || _script.Failed || _script.State.FindPlayer( actor ) != player ) return false;
		return editor ? Editor( player, actor, version ) : _script.Gui.PublicLease( player, actor ) == version;
	}

	public void Forget( SBHub hub, Guid id )
	{
		if ( _lanes.ContainsKey( id ) ) hub.Documents.Forget( _lanes[id] );
		_lanes.Remove( id );
		_editors.Remove( id );
		_choiceRevisions.Remove( id );
		_incoming.Remove( id );
	}

	public void Stop( SBHub hub )
	{
		foreach ( var lane in _lanes.Values ) hub.Documents.Forget( lane );
		_lanes.Clear();
		_editors.Clear();
		_choiceRevisions.Clear();
		_incoming.Clear();
	}

	List<string> ListParts( SBHub hub )
	{
		var provider = Provider( hub );
		if ( _list is not null && _listRevision == _book.Revision && _listMaximum == _book.Maximum && _listMetadata == _metadata ) return _list;
		_listRevision = _book.Revision;
		_listMaximum = _book.Maximum;
		_listMetadata = _metadata;
		_list = Parts( new SBDesignWire( _book, provider, null ).Editor( true ) );
		return _list;
	}

	void Queue( SBHub hub, SBDesignLane lane, List<string> parts, bool editor )
	{
		// Under sustained backpressure replace the private delta stream with a current list.
		if ( lane.Pending.Count >= 16 )
		{
			lane.Revoke();
			if ( editor )
			{
				lane.Pending.Add( new SBDesignMessage { Parts = ListParts( hub ), Private = true } );
				lane.Pending.Add( new SBDesignMessage { Parts = Parts( SBDesignWire.Grant( lane.CanForget ) ), Private = true } );
				parts = _choices;
			}
		}
		lane.Pending.Add( new SBDesignMessage { Parts = parts, Private = editor } );
		hub.Documents.Schedule( lane );
	}

	// A workbench receives selectable display names, never the rank editor's private rules or members.
	void Choices( SBHub hub, SBDesignLane lane )
	{
		var state = _script.State;
		// A rank can be renamed without a new resolver.
		var titles = SuperuserHost.Find( hub.Scene )?.LabelVersion ?? 0;
		if ( _authority != state.Resolver || _titles != titles )
		{
			_authority = state.Resolver;
			_titles = titles;
			var names = new Dictionary<string, string>();
			foreach ( var id in SuperuserMenuRankLists.Ids( state ) ) names[id] = SuperuserMenuJson.Title( state, id );
			var text = SBWorkbenchChoices.Encode( names, state.KnownPermissions() );
			if ( text != _choiceText )
			{
				_choiceText = text;
				_choices = Parts( text );
				_choiceRevision++;
			}
		}
		if ( _choiceRevisions.ContainsKey( lane.Player ) && _choiceRevisions[lane.Player] == _choiceRevision ) return;
		Queue( hub, lane, _choices, true );
		_choiceRevisions[lane.Player] = _choiceRevision;
	}

	public void Mounted( SBHub hub, Connection player, Guid version )
	{
		var actor = SuperuserHostState.PlayerId( player );
		if ( actor is null || version == Guid.Empty || _script.State.FindPlayer( actor ) != player || _script.Gui.PublicLease( player, actor ) != version ) return;
		Forget( hub, player.Id );
		Settings( hub );
		var lane = new SBDesignLane { Player = player.Id, Version = version };
		lane.Allowed = editor => Current( player, actor, version, editor );
		lane.Send = message => Emit( hub, player, version, message );
		_lanes.Add( player.Id, lane );
		_publication ??= new SBDesignPublication( _book, null, text => SBHub.Pieces( text ) );
		lane.Publish( _publication );
		hub.Documents.Schedule( lane );
		Refresh( hub, player, version );
	}

	// Settings and vanish can change without changing the surface mask. Never stream the private
	// list again just to report a different provider, or while this actor is no longer an editor.
	public void Refresh( SBHub hub, Connection player, Guid version )
	{
		Settings( hub );
		if ( _surface is null || !_lanes.ContainsKey( player.Id ) ) return;
		var lane = _lanes[player.Id];
		if ( lane.Version != version ) return;
		var actor = SuperuserHostState.PlayerId( player );
		if ( !Editor( player, actor, version ) )
		{
			if ( _editors.Remove( player.Id ) )
			{
				_incoming.Remove( player.Id );
				_choiceRevisions.Remove( player.Id );
				lane.CanForget = false;
				lane.Revoke();
				Queue( hub, lane, Parts( SBDesignWire.Closed ), false );
			}
			return;
		}
		var provider = Provider( hub );
		if ( _editors.ContainsKey( player.Id ) )
		{
			if ( _editors[player.Id] != _metadata ) Queue( hub, lane, Parts( SBDesignWire.Provider( provider ) ), true );
		}
		else Queue( hub, lane, ListParts( hub ), true );
		var canForget = _script.State.Resolver.RankGroup( actor ) == SuperuserGroup.OwnerId;
		if ( lane.CanForget != canForget )
		{
			lane.CanForget = canForget;
			Queue( hub, lane, Parts( SBDesignWire.Grant( canForget ) ), true );
		}
		Choices( hub, lane );
		_editors[player.Id] = _metadata;
	}

	void Fanout( SBHub hub, Connection caller, SBDesignEdit edit, bool published )
	{
		var wire = new SBDesignWire( _book, Provider( hub ), edit );
		if ( published ) _publication = new SBDesignPublication( _book, _publication, text => SBHub.Pieces( text ) );
		List<string> privateParts = null;
		foreach ( var lane in _lanes.Values )
		{
			if ( published )
			{
				lane.Publish( _publication );
				hub.Documents.Schedule( lane );
			}
			if ( !_editors.ContainsKey( lane.Player ) || edit.Publishes && edit.Revision == _book.Revision && lane.Player != caller.Id ) continue;
			_editors[lane.Player] = _metadata;
			privateParts ??= Parts( wire.Editor( true ) );
			Queue( hub, lane, privateParts, true );
		}
	}

	public static void Send( SBGuiApp app, string payload )
	{
		if ( !app.Workbench || !app.InputAllowed || app.Client.Hidden || app.Version == Guid.Empty || payload.Length > SBDesignEdit.Maximum ) throw new Exception( "The editor is unavailable." );
		var pieces = Parts( payload );
		for ( int i = 0; i < pieces.Count; i++ )
		{
			if ( SuperuserHost.IsHostMachine() ) Receive( app.Hub, Connection.Local, app.Program.Id, app.Version, i, pieces.Count, pieces[i] );
			else app.Hub.DesignInput( app.Program.Id, app.Version, i, pieces.Count, pieces[i] );
		}
	}

	public static void Receive( SBHub hub, Connection caller, string module, Guid version, int index, int count, string piece )
	{
		if ( !SuperuserHost.IsHostMachine() || caller is null || hub.GameObject.Network.Owner is not null || string.IsNullOrEmpty( module ) || module.Length > 48 || !SBParser.IsId( module ) ) return;
		var state = SuperuserHost.Find( hub.Scene )?.State;
		if ( state is null || !state.IsReady || state.Modules.Scripts.Startup is not null ) return;
		var actor = SuperuserHostState.PlayerId( caller );
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( script.Program.Id != module ) continue;
			var store = script.Designs;
			if ( store is null || !store._editors.ContainsKey( caller.Id ) || !store.Editor( caller, actor, version ) ) return;
			store.Input( hub, caller, actor, version, index, count, piece );
			return;
		}
	}

	void Input( SBHub hub, Connection caller, string actor, Guid version, int index, int count, string piece )
	{
		var now = RealTime.NowDouble;
		if ( !_incoming.ContainsKey( caller.Id ) || _incoming[caller.Id].Lease != version )
		{
			if ( _incoming.Count >= SuperuserArgumentParser.MaximumOnlinePlayers )
			{
				foreach ( var id in _incoming.Keys.ToList() ) if ( now > _incoming[id].Until ) _incoming.Remove( id );
				if ( _incoming.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) return;
			}
			_incoming[caller.Id] = new SBDesignTransfer( SBDesignEdit.Maximum ) { Lease = version };
		}
		var transfer = _incoming[caller.Id];
		if ( !transfer.AllowPiece( now ) ) return;
		var text = transfer.Add( index, count, piece, now );
		if ( text is null ) return;
		SBDesignEdit edit;
		bool published;
		var first = Active is null;
		try
		{
			if ( !transfer.AllowEdit( now ) || !_writes.Allow( now ) ) throw new Exception( "Too many document changes. Wait five seconds." );
			edit = new SBDesignEdit( _book.Schema, text );
			Settings( hub );
			if ( edit.Revision != _book.Revision ) throw new Exception( SBDesignBook.Conflict );
			if ( edit.Publishes && !_publishes.Allow( now ) ) throw new Exception( "Wait five seconds before publishing again." );
			published = Change( caller, actor, edit );
		}
		catch ( Exception error )
		{
			if ( !Editor( caller, actor, version ) ) return;
			var lane = _lanes[caller.Id];
			if ( error.Message == SBDesignBook.Conflict ) Queue( hub, lane, ListParts( hub ), true );
			Queue( hub, lane, Parts( SBDesignWire.Error( error.Message ) ), true );
			return;
		}
		if ( (published || edit.Op == "forget") && _script.Program.Capabilities.Contains( "gui.chatPreview" ) )
		{
			if ( published && first ) _script.State.Settings.Changed();
			SBChat.Refresh( _script.State );
		}
		Fanout( hub, caller, edit, published );
	}

	bool Change( Connection caller, string actor, SBDesignEdit edit )
	{
		var state = _script.State;
		var audit = Guid.NewGuid().ToString();
		var summary = "[sBreen: " + _script.Program.Id + "]";
		var action = "documents." + edit.Op;
		var targets = new List<string>();
		var intent = state.Audit( audit, SuperuserAuditStage.Intent, actor, caller.DisplayName, action, summary, targets, "", "" );
		if ( intent is null ) throw new Exception( "Could not audit this change." );
		state.Journal.Begin( intent );
		var success = false;
		try
		{
			var owner = edit.Op == "forget" && state.Resolver.RankGroup( actor ) == SuperuserGroup.OwnerId;
			var changed = _book.Commit( edit, text => state.WriteModuleData( _script.Program.Id, _file, text ), owner );
			success = true;
			return changed;
		}
		finally
		{
			var outcome = state.Audit( audit, SuperuserAuditStage.Outcome, actor, caller.DisplayName, action, summary, targets,
				success ? "success" : "failed", success ? "Document operation completed." : "Document operation refused." );
			state.Journal.End( state.Store, outcome );
		}
	}
}
