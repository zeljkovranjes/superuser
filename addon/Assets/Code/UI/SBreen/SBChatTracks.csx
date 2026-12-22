/// <summary>Tracks retain their children (including loaded media) when a player resizes the window.</summary>
public sealed class SBChatTracks : Sandbox.UI.Panel
{
	SBChatView _view;
	SBChatRow _row;
	SBChatColumns _columns;
	Sandbox.UI.Panel[] _cells = new Sandbox.UI.Panel[6];
	Sandbox.UI.Panel[] _bands = new Sandbox.UI.Panel[6];
	bool _mine;
	bool _reverse;
	bool _open;
	bool _grouped;
	bool _tag;
	int _mask;
	int _visible;
	public Sandbox.UI.Panel Body => _cells[SBChatSurface.Body];

	public SBChatTracks( SBChatView view, SBChatRow row )
	{
		_view = view;
		_row = row;
		var layout = view.Layout;
		var design = layout.Surface;
		_mine = row.Mine( view );
		_reverse = _mine && design.Get( "ownSide" ) == "true";
		AddClass( "sb-chat-tracks" );
		// An avatar beside the text is placed from the nearest positioned box. That has to be its own message.
		Style.Position = Sandbox.UI.PositionMode.Relative;
		var align = design.Get( "align" );
		if ( _reverse ) align = align == "Right" ? "Left" : "Right";
		SetClass( "align-right", align == "Right" );
		SetClass( "align-centre", align == "Centre" );
		for ( int i = 0; i <= SBChatSurface.Body; i++ )
		{
			var cell = AddChild<Sandbox.UI.Panel>( "chat-track" );
			_cells[i] = cell;
			cell.AddClass( "chat-track-" + i );
			if ( i == SBChatSurface.Body ) { SBChatPaint.Apply( cell, design, i ); continue; }
			if ( i == SBChatSurface.Time )
			{
				var time = row.Clock.Substring( 0, design.Get( "clock" ) == "Seconds" ? 8 : 5 ) + " UTC";
				SBChatPaint.Apply( SBChatRow.Literal( cell, time, "sb-chat-time" ), design, i );
				continue;
			}
			if ( i == SBChatSurface.Channel )
			{
				var label = SBChatRow.Literal( cell, row.Channel == "" ? "All" : row.Channel, "sb-chat-channel" );
				SBChatRow.Tint( label, row.ColorKey, false );
				SBChatPaint.Apply( label, design, i );
				continue;
			}
			if ( row.Sender == "" )
			{
				if ( i == SBChatSurface.Name ) row.Origin( cell );
				continue;
			}
			if ( i == SBChatSurface.Avatar && (!layout.Avatar && design.Get( SBChatSurface.Key( i ) + "when" ) == "Default" || design.Get( "avatarSide" ) == "Hidden") ) continue;
			var identity = cell.AddChild( new SBChatIdentity( view, row.Sender, row.Name ) );
			if ( i == SBChatSurface.Avatar )
			{
				var avatar = identity.AddChild( new SuperuserAvatar() );
				avatar.Show( row.Sender );
				var size = design.Number( "avatarSize", 22, 12, 64 );
				avatar.Style.Width = Sandbox.UI.Length.Pixels( size );
				avatar.Style.Height = Sandbox.UI.Length.Pixels( size );
				SBChatPaint.Apply( avatar, design, i );
			}
			if ( i == SBChatSurface.Name )
			{
				var label = SuperuserText.Clip( SBChatRow.Literal( identity, row.Name, "sb-chat-author" ) );
				label.Tooltip = row.Name;
				if ( layout.RankColor ) SBChatRow.Tint( label, row.Ink, false );
				SBChatPaint.Apply( label, design, i );
				row.Author( label );
			}
			if ( i == SBChatSurface.Tag )
			{
				if ( row.Person is not null && row.Person.Badge != "" ) SBChatRow.Literal( identity, row.Person.Badge, "sb-chat-role" );
				var choice = design.Get( "prefix" );
				if ( choice != "Rank only" && row.Tag != "" ) identity.AddChild( new SBStyledText() ).Show( row.Tag, row.Ink );
				else if ( choice != "Active tag" && row.Person is not null && row.Person.Rank != "" ) SuperuserText.Clip( SBChatRow.Literal( identity, row.Person.Rank, "sb-chat-role" ) );
				_tag = identity.ChildrenCount > 0;
				SBChatPaint.Apply( identity, design, i );
			}
		}
		AddClass( "measuring" );
	}

	public int Occupied()
	{
		if ( _mask != 0 && _open == _view.Expanded ) return _mask;
		_open = _view.Expanded;
		_columns = null;
		var design = _view.Layout.Surface;
		_mask = 1 << SBChatSurface.Body;
		for ( int part = 0; part < SBChatSurface.Body; part++ )
		{
			if ( part == SBChatSurface.Tag && !_tag || part == SBChatSurface.Avatar && _cells[part].ChildrenCount == 0 ) continue;
			if ( part == SBChatSurface.Channel && (_row.Channel == "private" || _row.Restricted) ) continue;
			var normal = part != SBChatSurface.Time && (part != SBChatSurface.Channel || _row.Channel != "");
			if ( part == SBChatSurface.Name && _row.Sender == "" || design.Show( part, _open, _mine, _row.Sender == "", _row.Channel == "private", normal ) )
				_mask |= 1 << part;
		}
		return _mask;
	}

	void Arrange( int width )
	{
		_visible = _view.VisibleParts;
		var columns = SBChatColumns.Mask( _mask, _visible, _view.Layout.Surface.Get( "flow" ) == "Stacked" );
		var tracks = _view.Tracks( width, _reverse, columns );
		_columns = tracks;
		RemoveClass( "measuring" );
		var avatar = _cells[SBChatSurface.Avatar];
		if ( tracks.Pinned )
		{
			if ( avatar.Parent != this ) avatar.Parent = this;
			avatar.Style.Position = Sandbox.UI.PositionMode.Absolute;
			avatar.Style.Left = Sandbox.UI.Length.Pixels( tracks.Left[0] );
			avatar.Style.Width = Sandbox.UI.Length.Pixels( tracks.Width[0] );
			avatar.Style.Top = Sandbox.UI.Length.Pixels( 0 );
			avatar.Style.MarginLeft = null;
		}
		else
		{
			avatar.Style.Position = Sandbox.UI.PositionMode.Relative;
			avatar.Style.Left = null;
		}
		for ( int i = 0; i < tracks.Count; i++ )
		{
			if ( _bands[i] is null ) _bands[i] = AddChild<Sandbox.UI.Panel>( "chat-band" );
			var band = _bands[i];
			var cursor = 0;
			var index = 0;
			while ( cursor < tracks.Available )
			{
				var next = -1;
				for ( int j = 0; j <= SBChatSurface.Body; j++ )
					if ( !(tracks.Pinned && j == 0) && tracks.Band[j] == i && tracks.Width[j] > 0 && tracks.Left[j] >= cursor && (next < 0 || tracks.Left[next] > tracks.Left[j]) ) next = j;
				if ( next < 0 ) break;
				var cell = _cells[next];
				if ( cell.Parent != band ) cell.Parent = band;
				band.SetChildIndex( cell, index );
				index++;
				cell.Style.Width = Sandbox.UI.Length.Pixels( tracks.Width[next] );
				cell.Style.MarginLeft = Sandbox.UI.Length.Pixels( tracks.Left[next] - cursor );
				cursor = tracks.Left[next] + tracks.Width[next];
			}
		}
		for ( int i = 0; i <= SBChatSurface.Body; i++ ) _cells[i].SetClass( "hidden", tracks.Width[i] == 0 );
		Refresh();
	}

	void Refresh()
	{
		_open = _view.Expanded;
		_grouped = _row.Panel.HasClass( "grouped" );
		// Above the text, the avatar's line holds nothing with a baseline and would end up without a height.
		if ( !_columns.Pinned && _columns.Width[0] > 0 ) _bands[_columns.Band[0]].Style.MinHeight = Sandbox.UI.Length.Pixels( (_mask & 1) != 0 && !_grouped ? _columns.Width[0] : 0 );
		Style.MinHeight = _columns.Pinned && (_mask & 1) != 0 && !_grouped ? Sandbox.UI.Length.Pixels( _columns.Width[0] ) : Sandbox.UI.Length.Pixels( 0 );
		var visible = 0;
		for ( int part = 0; part <= SBChatSurface.Body; part++ )
		{
			if ( _columns.Width[part] == 0 ) continue;
			var show = (_mask & (1 << part)) != 0 && (!_grouped || part == SBChatSurface.Body);
			_cells[part].SetClass( "empty-track", !show );
			if ( show && !(_columns.Pinned && part == 0) ) visible |= 1 << _columns.Band[part];
		}
		for ( int i = 0; i < _bands.Length; i++ ) if ( _bands[i] is not null ) _bands[i].SetClass( "hidden", (visible & (1 << i)) == 0 );
	}

	public override void Tick()
	{
		base.Tick();
		var width = (int)MathF.Floor( Box.Rect.Width * ScaleFromScreen );
		if ( width <= 0 || _mask == 0 ) return;
		if ( _columns is null || width != _columns.Available || _visible != _view.VisibleParts || _open != _view.Expanded ) Arrange( width );
		else if ( _grouped != _row.Panel.HasClass( "grouped" ) ) Refresh();
	}
}
