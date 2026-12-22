/// <summary>One producer. Publications die with the connection; property approvals die with the module.</summary>
public sealed class SBPublicStore
{
	public const int Limit = 16;
	public Dictionary<string, string> Exposed = new Dictionary<string, string>();
	readonly Dictionary<Guid, SBPublicRow> _players = new Dictionary<Guid, SBPublicRow>();
	readonly SBWindowLimit _writes = new SBWindowLimit( 128, 5 );
	readonly SBProgram _program;

	public SBPublicStore( SBProgram program ) { _program = program; }

	public static void Check( SBChecker checker, SBNode node )
	{
		var component = node.Children[0];
		var field = node.Children[1];
		if ( component.Op != "literal" || field.Op != "literal" || !SBPublicPolicy.Safe( component.Name ) || !SBPublicPolicy.Safe( field.Name ) )
			throw new Exception( node.Site.At + "stats.expose requires literal public component and property names." );
		checker.Capability( "game.property:" + component.Name + "." + field.Name );
	}

	bool Gate( string permission ) => permission == "" || SuperuserKey.IsValid( permission ) && SBDataValue.LocalPermission( _program, permission );

	public SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named, Guid connection, bool claimed, double now )
	{
		var permission = "";
		if ( named is not null && named.ContainsKey( "perm" ) )
		{
			permission = named["perm"].Text;
			if ( permission == "" ) return SBDataValue.Bool( false );
		}
		if ( name == "stats.publish" ) return SBDataValue.Bool( Publish( connection, args[1].Text, args[2], permission, now ) );
		return SBDataValue.Bool( name == "stats.expose" && Expose( args[0].Text, args[1].Text, permission, claimed ) );
	}

	public bool Expose( string component, string property, string permission, bool claimed )
	{
		if ( claimed || !Gate( permission ) || !SBPublicPolicy.Safe( component ) || !SBPublicPolicy.Safe( property ) ) return false;
		var path = component + "." + property;
		if ( !_program.Capabilities.Contains( "game.property:" + path ) ) return false;
		if ( Exposed.ContainsKey( path ) ) return Exposed[path] == permission;
		if ( Exposed.Count >= Limit ) return false;
		Exposed[path] = permission;
		return true;
	}

	public bool Publish( Guid connection, string key, SBValue value, string permission, double now )
	{
		if ( connection == Guid.Empty || !SBParser.IsId( key ) || !Gate( permission ) || !SBChecker.Matches( "scalar", value.Kind )
			|| value.Text.Length > 128 || SBChatText.Clean( value.Text, 128 ) != value.Text || !_writes.Allow( now ) ) return false;
		var name = _program.Id + ":" + key;
		if ( !_players.ContainsKey( connection ) )
		{
			if ( value.Text == "" ) return true;
			if ( _players.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) return false;
			_players[connection] = new SBPublicRow();
		}
		var row = _players[connection];
		if ( value.Text == "" )
		{
			row.Values.Remove( name );
			row.Gates.Remove( name );
			if ( row.Values.Count == 0 ) _players.Remove( connection );
			return true;
		}
		if ( row.Values.Count >= Limit && !row.Values.ContainsKey( name ) ) return false;
		row.Set( name, value.Text, permission );
		return true;
	}

	public SBPublicRow Published( Guid connection ) => _players.ContainsKey( connection ) ? _players[connection] : null;

	// The permission a published value asks for, empty for everyone, or null when nothing is published.
	public string Grant( Guid connection, string name )
	{
		var row = Published( connection );
		return row is not null && row.Values.ContainsKey( name ) ? row.Gate( name ) : null;
	}

	public void Project( Guid connection, SBPublicRow target, SBPublicKeys keys = null )
	{
		if ( !_players.ContainsKey( connection ) ) return;
		var row = _players[connection];
		foreach ( var key in row.Values.Keys )
		{
			if ( keys is not null && !keys.Has( key ) ) continue;
			target.Values[key] = row.Values[key];
			if ( row.Gates.ContainsKey( key ) ) target.Gates[key] = row.Gates[key];
		}
	}

	public void Disconnect( Guid connection ) => _players.Remove( connection );
}
