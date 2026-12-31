/// <summary>One hierarchy and role editor. Access checks and direct player exceptions open on demand.</summary>
public sealed class SuperuserRanksSection : SuperuserMenuSection
{
	public const string StyleSheetPath = "/Code/UI/Ranks/SuperuserRanks.scss";
	Sandbox.UI.Panel _body;
	SuperuserRanksView _ranks;
	Sandbox.UI.Panel _accessOnly;
	SuperuserRanksContext _context = new SuperuserRanksContext();
	int _version = -1;

	public override string Id() => "ranks";
	public override string Title() => SuperuserLocale.Text( "Ranks" );
	public override string Icon() => "lock";
	public override int Order() => 45;
	public override string Permission() => SuperuserPermissions.RanksManage + "|" + SuperuserPermissions.PermissionsExplain;
	public override float PopWidth() => 960f;
	public override float PopHeight() => 620f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.StyleSheet.Load( "/Code/UI/Settings/SuperuserSettings.scss" );
		body.StyleSheet.Load( StyleSheetPath );
		body.AddClass( "ranks" );
		_ranks = body.AddChild( new SuperuserRanksView( _context ) );
		_accessOnly = body.AddChild<Sandbox.UI.Panel>( "rank-access-only hidden" );
		var empty = SuperuserEmptyState.Add( _accessOnly, SuperuserLocale.Text( "Check a player's permissions and target immunity." ) );
		System.Action check = () => SuperuserRanksCheck.Open( _body, _context );
		SuperuserEmptyState.Action( empty, SuperuserLocale.Text( "Check Access" ), check );
	}

	public override void Shown() => _version = -1;

	public override void Update()
	{
		if ( _body is null ) return;
		var data = SuperuserMenuSections.Data( _body );
		if ( _version != data.Version() || _context.Data != data )
		{
			_context.Data = data;
			_version = data.Version();
			var ranks = data.IsOwner() || data.Has( SuperuserPermissions.RanksManage );
			_ranks.SetClass( "hidden", !ranks );
			_accessOnly.SetClass( "hidden", ranks || !data.Has( SuperuserPermissions.PermissionsExplain ) );
		}
		if ( !_ranks.HasClass( "hidden" ) ) _ranks.Pulse();
	}

	public override bool Back() => _ranks is not null && !_ranks.HasClass( "hidden" ) && _ranks.Back();

	public override void Open( string key )
	{
		if ( _body is null || string.IsNullOrEmpty( key ) ) return;
		Update();
		if ( key == ":check" || _ranks.HasClass( "hidden" ) ) SuperuserRanksCheck.Open( _body, _context );
		else if ( SuperuserSteamId.IsValid( key ) )
		{
			if ( _context.Data.IsOwner() ) SuperuserRanksPlayers.Open( _body, _context, key );
		}
		else _ranks.Pick( key );
	}
}
