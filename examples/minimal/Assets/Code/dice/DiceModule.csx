/// <summary>
/// The smallest useful Superuser addon: /dice with a setting for its sides, and a welcome line for players who join.
/// Superuser finds the class by itself. It runs once an owner turns it on in Modules.
/// </summary>
public sealed class DiceModule : SuperuserModule
{
	public override string Id() => "dice";
	public override string Title() => "Dice";
	public override string Description() => "Players roll dice in chat with /dice.";
	public override string Author() => "Your name";
	public override string Version() => "1.0.0";
	public override int ApiVersion() => 1;
	public override string Permissions() => "dice.roll";

	public override void Start()
	{
		// Every player may roll until an owner says otherwise in Ranks
		Superuser.Permission( "dice.roll", "Roll dice", "Run /dice.", "player" );
		Superuser.Setting( SuperuserSettingDescriptor.Integer( "dice.sides", "Sides", 6, 2, 100 ).Describe( "How many sides the dice have." ).Group( "Dice" ) );
		Superuser.Command( new SuperuserCommandDescriptor( "dice", "dice.roll", "Roll the dice.", SuperuserExecutionPolicy.ReadOnly ) );
	}

	public override void OnCommand( string command, Connection caller )
	{
		var sides = (int)Superuser.SettingNumber( "dice.sides" );
		Superuser.Reply( $"You rolled {Game.Random.Int( 1, sides )} of {sides}." );
	}

	public override void OnJoin( Connection player )
	{
		// True when Superuser only repeats the players who were already here
		if ( !Superuser.JoinRepeats() ) Superuser.Notify( player, "Type /dice to roll the dice." );
	}
}
