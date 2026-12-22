/// <summary>Offline VM host for the same document, index, audience and packet code as the running module.</summary>
public sealed class SBDataScenario : SBHost
{
	public const string Alice = "76561198000000001";
	public const string Bob = "76561198000000002";
	public const string Header = "module \"banktest\" {} data player { coins:int=4 @sync(\"owner\") title:string=\"new\" @sync(\"everyone\") notes:string=\"host_secret\" } "
		+ "data server { round:int=1 @sync(\"everyone\") confidential:string=\"staff_secret\" @sync(\"staff\") permitted:string=\"granted\" @sync(\"perm:banktest.read\") } "
		+ "table \"houses\" { owner:string @index price:int } ";
	public SBProgram Program;
	public SBSyncFeed Feed;
	public SBDataBook Table;
	public SBSyncCache Cache = new SBSyncCache();
	public List<string> Printed = new List<string>();

	public SBDataScenario( string source )
	{
		Program = SBCompiler.Compile( Header + source );
		Feed = new SBSyncFeed( Program.Data );
		Feed.Players = new SBDataBook( Program.Data, "player", null );
		Feed.Server = new SBDataBook( Program.Data, "server", null );
		Table = new SBDataBook( Program.Data, "houses", null );
	}

	public void Join()
	{
		var locals = new Dictionary<string, SBValue>();
		locals["p"] = new SBValue( "player", Alice );
		SBVm.Run( Program.Events[0], locals, this );
	}

	public SBSyncView View( string id )
	{
		var view = new SBSyncView { Viewer = id };
		view.Subjects.Add( Alice );
		view.Subjects.Add( Bob );
		Feed.Views[id] = view;
		view.Refresh( Feed );
		return view;
	}

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( name == "print" ) { Printed.Add( args[0].Text ); return new SBValue( "nil", "" ); }
		if ( name.StartsWith( "db." ) ) return Table.Db( name, args );
		if ( name.StartsWith( "data." ) )
		{
			var book = name == "data.server" || name.EndsWith( "Server" ) ? Feed.Server : Feed.Players;
			var rev = book.Revision;
			var result = book.Data( name, args );
			if ( book.Revision != rev ) Feed.Changed( book.ChangedId, book.ChangedField );
			return result;
		}
		if ( name == "sync.set" || name == "sync.setFor" ) return Feed.Set( name, args );
		if ( name.StartsWith( "sync." ) ) return Cache.Call( Program, name, args, Alice );
		return base.Call( name, args, named );
	}
}
