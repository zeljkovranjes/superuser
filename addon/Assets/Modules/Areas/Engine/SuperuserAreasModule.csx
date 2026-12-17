/// <summary>
/// Named areas with a message shown to players who walk in. Staff draw them in game (/area edit, saved per map) or
/// type their coordinates (/area add, saved for every map, as older versions did).
/// </summary>
public sealed class SuperuserAreasModule : SuperuserModule
{
	public const string Manage = "areas.manage";

	public override string Id() => "areas";
	public override string Title() => "Areas";
	public override string Description() => "Areas with a message shown on entering. Draw them in game with /area edit.";
	public override string Author() => "chomnr";
	public override string Version() => "1.1";
	public override bool EnabledByDefault() => false;

	public override void Start()
	{
		Superuser.Permission( Manage, "Manage areas", "Create and remove volumes.", "admin" );
		Superuser.Command( new SuperuserCommandDescriptor( "area", Manage, "Draw, change, list or remove areas. Example: /area edit spawn", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Choice( "action", "edit, save, cancel, list, message or remove; add takes typed coordinates.", new List<string> { "add", "remove", "edit", "save", "cancel", "list", "message" } ) )
			.Argument( SuperuserArgumentDescriptor.Text( "name", "The area's name, for example spawn." ).Optional() )
			.Argument( SuperuserArgumentDescriptor.Remainder( "detail", "edit: [#color] [height] [depth]. message: the text shown on entering. add: box minx miny minz maxx maxy maxz message, or polygon minz maxz x,y x,y x,y ... message." ).Optional() ) );
		SuperuserAreasNet.Ensure( Game.ActiveScene );
	}

	public override void Stop()
	{
		var net = SuperuserAreasNet.Find( Game.ActiveScene );
		if ( net is null ) return;
		net.Halt();
		net.GameObject.Destroy();
	}

	public override void OnLeave( Connection player )
	{
		var net = SuperuserAreasNet.Find( Game.ActiveScene );
		if ( net is not null && player is not null ) net.Leave( player );
	}

	public override void OnCommand( string command, Connection caller )
	{
		SuperuserAreas.Run( caller );
	}
}
