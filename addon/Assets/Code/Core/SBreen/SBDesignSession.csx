/// <summary>One session per GUI lease, shared by its workbench and public surfaces. Only explicit
/// save, rename, delete and publish operations leave the client. Undo and imports stay here.</summary>
public sealed class SBDesignSession
{
	public SBDesign Draft => _step.Value;
	public SBDesign Active { get; private set; }
	public SBWorkbenchChoices Choices { get; private set; }
	public Action<string> Send;
	public int Revision;
	public int Published => _live;
	public string Recovery { get; private set; } = "";
	SBDesignDrafts _drafts;
	List<SBDesignPacket> _inbox = new List<SBDesignPacket>();
	public bool Pending => _inbox.Count != 0;
	public void Attach( SBDesignDrafts drafts ) => _drafts = drafts;
	SBDesignSchema _schema;
	Dictionary<string, SBDesign> _saved = new Dictionary<string, SBDesign>();
	Dictionary<string, SBDesign> _links = new Dictionary<string, SBDesign>();
	Dictionary<string, SBDesign> _cells = new Dictionary<string, SBDesign>();
	List<SBDesignStep> _undo = new List<SBDesignStep>();
	List<SBDesignStep> _redo = new List<SBDesignStep>();
	SBDesignTransfer _transfer = new SBDesignTransfer( SBDesignWire.Maximum );
	SBDesignStep _step;
	SBDesign _submitted, _reviewed;
	string _preview, _source = "defaults", _active, _status = "", _provider = "", _pending = "";
	int _generation, _epoch;
	int _revision = -1, _live = -1, _used, _maximum = SuperuserModuleData.MaximumLength;
	bool _grouped, _dirty, _requested, _canForget;
	bool _sharedDirty, _unsaved, _unpublished;
	string _usage, _liveUsage;
	int _operations;
	double _sent;
	static double Now() => DateTime.UtcNow.Ticks / 10000000.0;

	public SBDesignSession( SBDesignSchema schema )
	{
		_schema = schema;
		_active = schema.First;
		Active = schema.Initial();
		Select( _active, Active, true );
	}

	public SBDesign Find( string name, bool workbench )
	{
		if ( string.IsNullOrEmpty( name ) ) return workbench ? Draft : Active;
		if ( workbench && name == "@active" ) return Active;
		if ( workbench && _saved.ContainsKey( name ) ) return _saved[name];
		if ( _links.ContainsKey( name ) ) return _links[name];
		return _schema.Presets.ContainsKey( name ) ? _schema.Presets[name] : Active;
	}

	void Assess()
	{
		_sharedDirty = !Draft.SamePart( Active, true );
		_unsaved = !Draft.SamePart( _step.Baseline, false );
		_dirty = _unsaved || _sharedDirty;
		var live = _links.ContainsKey( _step.Name ) ? _links[_step.Name] : Active;
		_unpublished = _sharedDirty || !Draft.SamePart( live, false );
		_usage = null;
		_liveUsage = null;
	}

	string Usage( string name, bool liveOnly = false )
	{
		if ( !_schema.Shared || name == "" ) return "";
		var live = Active.Usage( name );
		var pending = liveOnly ? "" : Draft.Usage( name );
		if ( pending != "" && pending != live ) live += (live == "" ? "" : ", ") + pending;
		if ( name == _active ) live = live == "" ? "Default" : "Default, " + live;
		return live;
	}

	public string Info( string key )
	{
		if ( key == "presets" ) return string.Join( ",", _schema.Presets.Keys );
		if ( key == "published" )
		{
			if ( _links.Count == 0 ) return _active;
			var names = new StringBuilder( _active );
			foreach ( var name in _links.Keys ) if ( name != _active ) names.Append( ',' ).Append( name );
			return names.ToString();
		}
		if ( key == "saved" ) return string.Join( ",", _saved.Keys );
		if ( key == "name" ) return _step.Name;
		if ( key == "source" ) return _source;
		if ( key == "active" ) return _active;
		if ( key == "status" ) return _status;
		if ( key == "dirty" ) return _dirty ? "true" : "false";
		if ( key == "sharedDirty" ) return _sharedDirty ? "true" : "false";
		if ( key == "unsaved" ) return _unsaved ? "true" : "false";
		if ( key == "unpublished" ) return _unpublished ? "true" : "false";
		if ( key == "usage" ) return _usage ??= Usage( _step.Name );
		if ( key == "liveUsage" ) return _liveUsage ??= Usage( _step.Name, true );
		if ( key == "undo" ) return _undo.Count > 0 ? "true" : "false";
		if ( key == "redo" ) return _redo.Count > 0 ? "true" : "false";
		if ( key == "chatbox" ) return _provider;
		if ( key == "canForget" ) return _canForget ? "true" : "false";
		if ( key == "used" ) return _used.ToString();
		if ( key == "maximum" ) return _maximum.ToString();
		return "";
	}

	public void Begin()
	{
		_grouped = false;
		_requested = false;
		_operations = 0;
	}

	void Select( string name, SBDesign value, bool follow = false )
	{
		_step = new SBDesignStep { Name = name, Baseline = value, Value = value.Copy(), Seed = follow ? value : null, Epoch = _epoch };
		Assess();
		_undo.Clear();
		_redo.Clear();
		_grouped = false;
	}

	void Push( SBDesignStep next )
	{
		if ( !_grouped )
		{
			if ( _undo.Count == 32 ) _undo.RemoveAt( 0 );
			_undo.Add( _step );
			_grouped = true;
		}
		_redo.Clear();
		_step = next;
		Assess();
	}

	void Replace( SBDesign next )
	{
		if ( next.Same( Draft ) ) return;
		next.Validate();
		Push( _step.Edit( next ) );
	}

	void Load( string name, bool live )
	{
		SBDesignStep next;
		if ( live )
		{
			if ( name != _active && !_links.ContainsKey( name ) ) throw new Exception( "Choose a live document." );
			var current = name == _active ? Active : _links[name];
			next = new SBDesignStep { Name = name, Value = _schema.Shared ? current.WithAssignments( Draft ) : current.Copy(), Baseline = current, Epoch = _epoch };
		}
		else if ( _saved.ContainsKey( name ) )
		{
			var saved = _saved[name];
			next = new SBDesignStep { Name = name, Value = _schema.Shared ? saved.WithAssignments( Draft ) : saved.Copy(), Baseline = saved, Epoch = _epoch };
		}
		else if ( _schema.Presets.ContainsKey( name ) )
		{
			var preset = _schema.Presets[name];
			var value = preset.WithBehaviour( Draft );
			value.Validate();
			var seed = _step.Seed is not null && (_source == "settings" || _live < 0) ? preset.WithBehaviour( Active ) : null;
			next = new SBDesignStep { Name = name, Value = value, Baseline = seed ?? value, Seed = seed, RulesOnly = true, Epoch = _epoch };
		}
		else throw new Exception( "Choose a saved document or preset." );
		if ( _step.Epoch != _epoch && _sharedDirty ) next.Epoch = _step.Epoch;
		_grouped = false;
		Push( next );
	}

	void Undo( List<SBDesignStep> from, List<SBDesignStep> to )
	{
		if ( from.Count == 0 ) return;
		var next = from[from.Count - 1];
		if ( _source == "settings" ) next.Rebase( Active );
		to.Add( _step );
		_step = next;
		from.RemoveAt( from.Count - 1 );
		Assess();
		_grouped = false;
	}

	public string PreviewImport( string json )
	{
		_preview = null;
		_reviewed = null;
		try
		{
			var changes = Draft.BehaviourChanges( _schema.Import( json ) );
			if ( changes != "" ) { _preview = json; _reviewed = Draft; }
			return changes;
		}
		catch ( Exception error ) { _status = SBChatText.Clean( error.Message, 240 ); return ""; }
	}

	public string Import( string json ) => ApplyImport( json, false );
	public string ConfirmImport( string json ) => ApplyImport( json, true );

	string ApplyImport( string json, bool confirmed )
	{
		Revision++;
		try
		{
			var value = _schema.Import( json ).WithAssignments( Draft );
			if ( confirmed )
			{
				if ( json != _preview || _reviewed != Draft ) throw new Exception( "The draft or import changed. Review the behaviour settings again." );
			}
			else
			{
				var changes = Draft.BehaviourChanges( value );
				if ( changes != "" ) throw new Exception( "Review these behaviour settings before importing: " + changes );
			}
			Begin();
			Push( new SBDesignStep { Name = _step.Name, Value = value, Baseline = _step.Baseline, Epoch = _step.Epoch } );
			_status = "Imported into the draft.";
			return "";
		}
		catch ( Exception error ) { _status = SBChatText.Clean( error.Message, 240 ); return _status; }
		finally { _preview = null; _reviewed = null; }
	}

	public string Export()
	{
		var local = Draft.Local();
		if ( _schema.Module == "" ) return local.Export();
		var portable = local.Object();
		portable["$document"] = JsonValue.Create( _schema.Marker );
		return portable.ToJsonString();
	}

	public void Edit( string action, string key, string value )
	{
		if ( _operations >= 32 )
		{
			_status = "Limit: 32 edits per gesture.";
			return;
		}
		_operations++;
		Revision++;
		_status = "";
		try
		{
			if ( action == "set" )
			{
				var next = Draft.Copy();
				next.Set( key, value );
				Replace( next );
			}
			else if ( action == "copy" || action == "clear" || action == "move" || action == "remove" ) Replace( Draft.Rows( action, key, value ) );
			else if ( action == "undo" ) Undo( _undo, _redo );
			else if ( action == "redo" ) Undo( _redo, _undo );
			else if ( action == "new" || action == "reset" )
			{
				var reset = action == "reset";
				var valueToLoad = reset ? Active : new SBDesign( _schema ).WithAssignments( Draft );
				_grouped = false;
				Push( new SBDesignStep { Name = reset ? _active : "", Value = valueToLoad.Copy(), Baseline = valueToLoad, Seed = reset ? Active : null, Epoch = !reset && _sharedDirty ? _step.Epoch : _epoch } );
				_grouped = false;
			}
			else if ( action == "load" || action == "live" ) Load( key, action == "live" );
			else if ( action == "save" || action == "publish" || action == "release" || action == "default" || action == "apply" || action == "update" || action == "rename" || action == "delete" || action == "forget" ) Request( action, key, value );
			else throw new Exception( "Unknown document action." );
		}
		catch ( Exception error ) { _status = SBChatText.Clean( error.Message, 240 ); }
	}

	void Request( string op, string key, string value )
	{
		if ( Send is null || _revision < 0 ) throw new Exception( "The editor is not connected. Reopen the studio." );
		var name = key == "" ? _step.Name : key;
		if ( op == "apply" ) name = _active;
		if ( (op == "publish" || op == "release" || op == "default" || op == "apply") && name == "" ) name = "Untitled";
		if ( op == "delete" )
		{
			var usedBy = Usage( name );
			if ( usedBy != "" ) throw new Exception( "Reassign before deleting. Used by: " + usedBy + "." );
		}
		if ( op != "forget" && !SBDesignSchema.ValidName( name ) ) throw new Exception( "Use 1 to 40 letters, digits, spaces, apostrophes or hyphens for the name." );
		if ( _step.Epoch != _epoch && (op != "save" || _saved.ContainsKey( name )) ) throw new Exception( SBDesignBook.Conflict );
		if ( _requested ) throw new Exception( "Only one server change per gesture." );
		if ( _pending != "" && Now() - _sent < 10 ) throw new Exception( "Wait for the previous change to finish." );
		_requested = true;
		var id = Guid.NewGuid().ToString( "N" );
		var request = op == "forget" ? SBDesignEdit.Forget( id, _revision, key, value ) : SBDesignEdit.Encode( id, _revision, op, name, _step.Name, Draft, _generation );
		_pending = id;
		_submitted = Draft;
		_sent = Now();
		_status = "Waiting for the server.";
		try { Send( request ); }
		catch ( Exception ) { _pending = ""; _submitted = null; throw; }
	}

	void Hold()
	{
		if ( _drafts is null || !_dirty && !_unpublished && _step.Name == _active && _undo.Count == 0 && _redo.Count == 0 && Recovery == "" && _pending == "" ) return;
		_drafts.Hold( _schema.Module, new SBDesignResume { Step = _step, Revision = _revision, Conflict = _step.Epoch != _epoch, Recovery = Recovery, Export = Export() } );
	}

	public void Suspend()
	{
		Hold();
		_drafts?.Detach( this );
		_inbox.Clear();
		Send = null;
	}

	void Restore( int revision )
	{
		var saved = _drafts?.Take( _schema.Module );
		if ( saved is null ) return;
		try
		{
			_step = saved.Restore( _schema, _epoch, _source == "settings" ? Active : null );
			Assess();
			Recovery = saved.Changed ? saved.Export : saved.Recovery;
			_status = saved.Changed ? "Some fields changed. Export the previous draft to keep the original." : "Draft restored.";
			if ( saved.Conflict || saved.Revision >= 0 && revision != saved.Revision ) { _epoch++; _status += " " + SBDesignBook.Conflict; }
		}
		catch ( Exception error )
		{
			Recovery = saved.Export;
			_status = "Draft could not be restored. Export the previous draft. " + SBChatText.Clean( error.Message, 120 );
		}
	}

	public void Part( int index, int count, string piece )
	{
		var text = _transfer.Add( index, count, piece, Now() );
		if ( text is null ) return;
		try
		{
			var batch = new SBDesignPacket( text );
			if ( batch.Op == "closed" )
			{
				// Never leave a queued private list able to restore a withdrawn grant.
				for ( int i = _inbox.Count - 1; i >= 0; i-- ) if ( !_inbox[i].Public ) _inbox.RemoveAt( i );
				if ( !Pending ) _drafts?.Detach( this );
				Revision++;
				Receive( batch );
				return;
			}
			if ( !Pending ) _drafts?.Schedule( this );
			_inbox.Add( batch );
		}
		catch ( Exception error ) { Failed( error ); }
	}

	void Failed( Exception error )
	{
		Revision++;
		_status = "Document sync failed: " + SBChatText.Clean( error.Message, 160 );
	}

	public void Advance()
	{
		var batch = _inbox[0];
		try
		{
			if ( !batch.Advance( _schema ) ) return;
			Revision++;
			Receive( batch );
		}
		catch ( Exception error ) { Failed( error ); }
		_inbox.RemoveAt( 0 );
	}

	void Receive( SBDesignPacket batch )
	{
		var op = batch.Op;
		var packet = batch.Header;
		if ( op == "closed" )
		{
			Hold();
			Recovery = "";
			Choices = null;
			_saved.Clear();
			_revision = -1;
			_used = 0;
			_provider = "";
			_canForget = false;
			_pending = "";
			_submitted = null;
			_preview = null;
			_reviewed = null;
			Select( _active, Active, true );
			_status = "Editor permission withdrawn.";
			return;
		}
		if ( op == "grant" )
		{
			_canForget = _revision >= 0 && packet["forget"].GetValue<bool>();
			return;
		}
		if ( op == "choices" )
		{
			if ( _revision >= 0 ) Choices = new SBWorkbenchChoices( packet );
			return;
		}
		if ( op == "provider" )
		{
			if ( _revision >= 0 ) _provider = SuperuserJson.Text( packet, "provider", 48, "documents" );
			return;
		}
		if ( op == "error" )
		{
			_status = SuperuserJson.Text( packet, "message", 240, "documents" );
			if ( _status == SBDesignBook.Conflict ) _epoch++;
			_pending = "";
			_submitted = null;
			return;
		}
		var revision = (int)SuperuserJson.Long( packet, "revision", "documents" );
		if ( op == "live" || op == "settings" || op == "defaults" )
		{
			if ( revision <= _live && !(_live == 2147483647 && revision == 1) ) return;
			var name = SuperuserJson.Text( packet, "name", 40, "documents" );
			var names = batch.Names;
			var refs = batch.Refs;
			var cells = batch.Values;
			foreach ( var id in refs )
			{
				if ( cells.ContainsKey( id ) ) continue;
				if ( !_cells.ContainsKey( id ) ) throw new Exception( "Missing published document." );
				cells.Add( id, _cells[id] );
			}
			var value = cells[refs[0]];
			if ( packet.ContainsKey( "shared" ) ) value = value.WithAssignments( cells[refs[refs.Count - 1]] );
			var links = new Dictionary<string, SBDesign>();
			for ( int i = 0; i < names.Count; i++ ) links.Add( names[i], cells[refs[i + 1]] );
			var generation = op == "settings" ? (int)SuperuserJson.Long( packet, "generation", "settings" ) : 0;
			if ( _live < 0 && !_dirty && _undo.Count == 0 && _redo.Count == 0 ) Select( name, value, true );
			else if ( op == "settings" && _step.Seed is not null )
			{
				try
				{
					_step.Rebase( value );
					Assess();
				}
				catch ( Exception error )
				{
					_epoch++;
					_status = "Settings could not fit the draft. Reset before publishing. " + SBChatText.Clean( error.Message, 120 );
				}
			}
			else if ( _schema.Shared && !_sharedDirty ) _step.Value = Draft.WithAssignments( value );
			_generation = generation;
			_source = op == "live" ? "published" : op;
			_cells = cells;
			_active = name;
			Active = value;
			_links = links;
			_live = revision;
			Assess();
			return;
		}
		if ( revision < _revision && !(_revision == 2147483647 && revision == 1) ) return;
		var provider = SuperuserJson.Text( packet, "provider", 48, "documents" );
		var used = (int)SuperuserJson.Long( packet, "used", "documents" );
		var maximum = (int)SuperuserJson.Long( packet, "maximum", "documents" );
		if ( op == "list" )
		{
			_saved = batch.Values;
			if ( _revision < 0 ) Restore( revision );
			if ( _revision >= 0 && revision != _revision ) _epoch++;
		}
		else
		{
			var own = SuperuserJson.Text( packet, "id", 32, "documents" ) == _pending;
			if ( revision == _revision && !own ) return;
			if ( revision != _revision && revision != (_revision == 2147483647 ? 1 : _revision + 1) ) throw new Exception( "Missed a change. Reopen the studio." );
			var name = SuperuserJson.Text( packet, "name", 40, "documents" );
			var previous = SuperuserJson.Text( packet, "previous", 40, "documents" );
			if ( op == "save" || batch.Values is not null && batch.Values.ContainsKey( name ) ) _saved[name] = batch.Values[name];
			else if ( op == "delete" ) _saved.Remove( name );
			else if ( op == "rename" )
			{
				_saved[name] = _saved[previous];
				_saved.Remove( previous );
				_step.Rename( previous, name );
				foreach ( var step in _undo ) step.Rename( previous, name );
				foreach ( var step in _redo ) step.Rename( previous, name );
				Assess();
			}
			else if ( op != "publish" && op != "release" && op != "apply" && op != "default" && op != "update" && op != "forget" ) throw new Exception( "Unknown document update." );
			if ( own )
			{
				if ( op == "save" || op == "publish" || op == "release" || op == "default" || op == "update" )
				{
					_step.Name = name;
					_step.Baseline = op != "save" && _saved.ContainsKey( name ) ? _saved[name] : _submitted;
					if ( op != "save" ) _step.Seed = null;
					Assess();
				}
				else if ( op == "delete" && name == _step.Name ) { _step.Name = ""; _dirty = true; _unsaved = true; _usage = null; _liveUsage = null; }
				_step.Epoch = _epoch;
				_pending = "";
				_submitted = null;
				_status = op == "forget" ? "Entry forgotten." : op == "apply" ? "Assignments published." : op == "publish" || op == "release" || op == "default" || op == "update" ? "Published." : op == "save" ? "Saved." : op == "rename" ? "Renamed." : "Deleted.";
			}
			else if ( op != "forget" )
			{
				_epoch++;
				_status = SBDesignBook.Conflict;
			}
		}
		_provider = provider;
		_used = used;
		_maximum = maximum;
		_revision = revision;
	}
}
