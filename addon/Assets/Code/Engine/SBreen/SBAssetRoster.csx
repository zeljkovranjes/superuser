/// <summary>Roster reads only, scoped to the editor. No running module instance, caller effects or arbitrary player lookup.</summary>
public sealed class SBAssetRoster : SBHost
{
	SuperuserHostState _state;
	string _actor;
	List<string> _ids;

	public SBAssetRoster( SuperuserHostState state, string actor )
	{
		_state = state;
		_actor = actor;
	}

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		_ids ??= SBDataApi.VisibleRoster( _state, _actor );
		if ( name == "people.count" ) return SBDataValue.Int( _ids.Count );
		if ( name == "people.at" ) return SBDataValue.At( _ids, args[0] );
		var id = SBDataValue.Handle( args[0] );
		if ( !_ids.Contains( id ) ) throw new Exception( "Unknown player in picker." );
		if ( name == "player.id" ) return SBDataValue.Text( id );
		if ( name == "player.rank" ) return SBDataValue.Text( _state.Resolver.RankGroup( id ) );
		if ( name == "player.name" )
		{
			var display = SBChatText.Clean( _state.FindPlayer( id ).DisplayName, 128 );
			return SBDataValue.Text( string.IsNullOrWhiteSpace( display ) ? id : display );
		}
		throw new Exception( "Unknown player field in picker." );
	}
}
