/// <summary>One server sample shared by every audience and GUI program.</summary>
public sealed class SBPublicPlayer
{
	public Connection Client;
	public string Id, Ticket;
	public SBPublicRow Row = new SBPublicRow();
	public GameObject Body;
	readonly List<SBPublicComponent> _components = new List<SBPublicComponent>();
	SuperuserRankResolver _resolver;
	string _membership, _rank, _role;
	string _source, _title, _display, _nameStyle, _labelStyle;
	int _labels = -1, _titles = -1;
	long _nextMinute;
	string _played;

	// A rank can be renamed without anyone's rank changing.
	public bool Ranks( SuperuserHostState state, int labels )
	{
		if ( _resolver == state.Resolver && _titles == labels ) return false;
		_resolver = state.Resolver;
		_titles = labels;
		var membership = SBPublicRow.Roles( _resolver, state.Data.Ranks, Id );
		var role = _resolver.RankGroup( Id );
		var rank = SuperuserMenuJson.Title( state, role );
		var changed = _role is not null && (_role != role || _rank != rank || _membership != membership);
		_membership = membership;
		_role = role;
		_rank = rank;
		return changed;
	}

	void Label( SuperuserHost host, SBPublicSamples samples )
	{
		var keys = samples.Keys;
		if ( _labels != host.LabelVersion || _display != Client.DisplayName || _source is null )
		{
			_labels = host.LabelVersion;
			_display = Client.DisplayName;
			var tags = host.PlayerTags;
			tags.Read( host.Ranks );
			var source = samples.Styles?.Get( "player", Id ) ?? "";
			if ( source == "" ) source = samples.Styles?.Get( "rank", host.State.Resolver.RankGroup( Id ) ) ?? "";
			_source = tags.Source( Id, false );
			// The tag of a player without a style is their rank's name, which is no prefix.
			if ( source == "" && _source == SBPublicLabel.Escape( SuperuserMenuJson.Title( host.State, host.State.Resolver.RankGroup( Id ) ) ) ) _source = "";
			_title = SBPublicLabel.Title( _source, samples.Prefixes.ContainsKey( _source ) ? samples.Prefixes[_source] : "" );
			var name = SBChatText.Clean( _display, 64 );
			_nameStyle = SBChatText.Clean( SBPublicLabel.Styled( _source, name, false ), SBPublicLabel.MaxStyled );
			_labelStyle = SBChatText.Clean( SBPublicLabel.Styled( _source, name, true ), SBPublicLabel.MaxStyled );
		}
		if ( _title != "" && keys.Has( "prefixName" ) ) Row.Values["prefixName"] = _title;
		if ( keys.Has( "styledName" ) ) Row.Values["styledName"] = _nameStyle;
		if ( keys.Has( "styledLabel" ) ) Row.Values["styledLabel"] = _labelStyle;
	}

	public void Sample( SuperuserHost host, SBPublicSamples samples )
	{
		var state = host.State;
		var keys = samples.Keys;
		Row.Begin();
		if ( keys.Ranks )
		{
			Ranks( state, host.LabelVersion );
			if ( keys.Role ) Row.Values["role"] = _role;
			if ( keys.Roles ) Row.Values["roles"] = _membership;
			if ( keys.Rank ) Row.Values["rank"] = _rank;
		}
		if ( keys.Number( SBPublicRow.Ping ) && Client.Ping >= 0 ) Row.Number( SBPublicRow.Ping, MathF.Ceiling( Client.Ping ) );
		if ( keys.Playtime )
		{
			var now = SuperuserHostState.Now();
			if ( now >= _nextMinute )
			{
				var record = state.Menu.Seen.Player( Id );
				if ( record is not null )
				{
					var seconds = SBDataValue.TimePlayed( record, now, true );
					_played = SBPublicLabel.Minutes( seconds ).ToString();
					_nextMinute = now + 60 - seconds % 60;
				}
			}
			if ( _played is not null ) Row.Values["playtime"] = _played;
		}
		if ( keys.Labels ) Label( host, samples );
		Body = keys.Body || samples.Range ? samples.Body( host, Client ) : null;
		if ( keys.Body ) samples.Game.PublicRead( host, Client, Body, Row, keys );
		var count = 0;
		if ( Body is not null && samples.Inspect )
		{
			foreach ( var component in Body.Components.GetAll<Component>( FindMode.Enabled | FindMode.InSelf ) )
			{
				if ( count >= 24 ) break;
				if ( !component.Active ) continue;
				if ( count == _components.Count ) _components.Add( new SBPublicComponent() );
				_components[count++].Sample( component, samples, Row );
			}
		}
		if ( count < _components.Count ) _components.RemoveRange( count, _components.Count - count );
		if ( keys.Dynamic || keys.Publications.Count > 0 ) foreach ( var store in samples.Producers ) store.Project( Client.Id, Row, keys );
		Row.End();
	}
}
