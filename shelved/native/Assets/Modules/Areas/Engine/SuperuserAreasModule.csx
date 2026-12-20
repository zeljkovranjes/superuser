/// <summary>
/// The Area Manager: named areas drawn in game (/area edit, saved per map) or typed (/area add, saved for every map),
/// each with its own rules for whom they apply to: entry, safe zone, damage over time, props, tools, the physgun,
/// weapons, noclip, vehicles, and welcome titles and messages. It replaces prop-free zones: they are brought in as
/// areas, and /propzone keeps working while the Gameplay module runs (also with the Area Manager off).
/// </summary>
public sealed class SuperuserAreasModule : SuperuserModule
{
	public const string Manage = "areas.manage";
	public const string Bypass = "areas.bypass";

	public override string Id() => "areas";
	public override string Title() => "Area Manager";
	public override string Description() => "Areas with their own rules: entry, safe zones, building, tools, weapons, noclip, vehicles, damage and welcome titles.";
	public override string Author() => "chomnr";
	public override string Version() => "2.0";

	public override void Start()
	{
		Superuser.Permission( Manage, "Manage areas", "Create and remove volumes.", "admin" );
		Superuser.Permission( Bypass, "Bypass area restrictions", "Ignore area restrictions, including safe-zone damage and grabbing. Does not override gameplay or prop protection.", "" );
		SuperuserAreasCommands.Register();
		Superuser.MenuList( SuperuserAreas.ListName, Manage );
		Superuser.MenuList( SuperuserAreas.AreaList, Manage );
		Superuser.MenuList( SuperuserAreasPages.ChoiceList, Manage );
		SuperuserAreasNet.Ensure( Game.ActiveScene, true );
	}

	public override void Stop()
	{
		SuperuserAreasNet.Release( Game.ActiveScene, true );
	}

	public override void OnLeave( Connection player )
	{
		var net = SuperuserAreasNet.Find( Game.ActiveScene );
		if ( net is not null && player is not null ) net.Leave( player );
	}

	public override void OnCommand( string command, Connection caller )
	{
		SuperuserAreasCommands.Run( caller );
	}

	public override void OnDamage( GameObject victim, GameObject attacker )
	{
		if ( SuperuserAreasEvents.Refuses( victim, attacker ) ) Superuser.Cancel();
	}

	public override void OnPhysgunGrab( Connection grabber, GameObject target )
	{
		if ( SuperuserAreasEvents.RefusesGrab( grabber, target ) ) Superuser.Cancel();
	}

	public override string MenuPage( Connection caller, string list, string key, string search, int page )
		=> SuperuserAreasPages.Page( caller, list, key, search, page );
}
