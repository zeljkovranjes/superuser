/// <summary>
/// The Area Manager's Sandbox support: the event listeners for spawning, tools and weapons
/// (<see cref="SuperuserAreasSandboxHooks"/>), hurting a player for damage over time, physgun holds for entry, the
/// builder's help beside Sandbox's HUD, and noclip held in areas that forbid it (as the Gameplay module holds it).
/// </summary>
public sealed class SuperuserAreasSandboxGame : SuperuserAreaGame
{
	bool _noclipCleared;

	public override void Attach( GameObject holder )
	{
		if ( holder.Components.Get<SuperuserAreasSandboxHooks>() is not null ) return;
		var hooks = holder.Components.Create<SuperuserAreasSandboxHooks>();
		hooks.Flags = hooks.Flags | ComponentFlags.NotNetworked | ComponentFlags.NotSaved;
	}

	public override bool Hurt( GameObject body, int amount )
	{
		var player = body is null ? null : body.Components.Get<Player>( FindMode.EnabledInSelf );
		if ( player is null || !player.IsValid() ) return false;
		player.OnDamage( new DamageInfo( (float)amount, null, null ) );
		return true;
	}

	public override bool Held( GameObject body )
	{
		if ( body is null || !body.IsValid() ) return false;
		var root = body.Root;
		foreach ( var physgun in body.Scene.GetAllComponents<Physgun>() )
			if ( physgun.IsGrabbing( root ) ) return true;
		return false;
	}

	public override Sandbox.UI.Panel HudParent( Scene scene )
	{
		var layer = scene.Get<HudLayer>();
		if ( !layer.IsValid() || layer.Canvas is null || !layer.Canvas.IsValid ) return null;
		return layer.Canvas.Parent;
	}

	// Sandbox toggles noclip on the rising edge of "noclip": hold it off, and turn noclip off once if it is on
	public override void HoldNoclip( bool blocked )
	{
		if ( !blocked )
		{
			_noclipCleared = false;
			return;
		}
		var player = Player.FindLocalPlayer();
		if ( player is null || !player.IsValid() )
		{
			Input.Clear( "noclip" );
			return;
		}
		if ( player.IsNoclipping && !_noclipCleared )
		{
			Input.Clear( "noclip" );
			_noclipCleared = true;
		}
		else if ( player.IsNoclipping )
		{
			Input.SetAction( "noclip", true );
			_noclipCleared = false;
		}
		else
		{
			_noclipCleared = false;
			Input.Clear( "noclip" );
		}
		var noclip = player.Components.Get<NoclipMoveMode>( true );
		if ( noclip is not null && noclip.Enabled ) noclip.Enabled = false;
	}
}
