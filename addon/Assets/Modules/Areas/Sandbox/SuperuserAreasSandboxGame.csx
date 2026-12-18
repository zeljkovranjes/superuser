/// <summary>
/// The Area Manager's Sandbox support: the event listeners for spawning, tools and weapons
/// (<see cref="SuperuserAreasSandboxHooks"/>), hurting a player for damage over time, physgun holds for entry, the
/// builder's help beside Sandbox's HUD, and noclip held in areas that forbid it (as the Gameplay module holds it).
/// </summary>
public sealed class SuperuserAreasSandboxGame : SuperuserAreaGame
{
	bool _noclipCleared;
	float _noticeAt;

	public override void Attach( GameObject holder )
	{
		if ( holder.Components.Get<SuperuserAreasSandboxHooks>() is not null ) return;
		var hooks = holder.Components.Create<SuperuserAreasSandboxHooks>();
		hooks.Flags = hooks.Flags | ComponentFlags.NotNetworked | ComponentFlags.NotSaved;
	}

	public override List<string> Choices( bool tools ) => SuperuserGameplayCatalog.Names( tools );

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

	public override GameObject Weapon( GameObject body )
	{
		if ( body is null || !body.IsValid() ) return null;
		var inventory = body.Components.Get<PlayerInventory>( FindMode.EverythingInSelfAndDescendants );
		var weapon = inventory is null ? null : inventory.ActiveWeapon;
		// The physgun and the toolgun have their own rules.
		return weapon is null || !weapon.IsValid() || weapon is ScreenWeapon ? null : weapon.GameObject;
	}

	public override string WeaponName( GameObject weapon ) => SuperuserGameplayHooks.WeaponName( weapon );

	public override void Release( GameObject target )
	{
		var player = Player.FindLocalPlayer();
		if ( player is null || !player.IsValid() ) return;
		var gun = player.Components.Get<Physgun>( FindMode.EnabledInSelfAndDescendants );
		if ( gun is not null && gun.IsGrabbing( target.Root ) )
		{
			gun._state = new Physgun.GrabState();
			gun._stateHovered = new Physgun.GrabState();
			Input.Clear( "attack1" );
			Input.Clear( "attack2" );
		}
		var hands = player.Components.Get<PlayerCarry>();
		if ( hands is not null && hands.IsCarrying && hands.Held.Id == target.Id ) hands.Drop();
	}

	// The trigger stays on cooldown while the weapon in hand is forbidden here (firing runs on the owner's machine)
	public override void HoldFire( bool blocked )
	{
		if ( !blocked ) return;
		var player = Player.FindLocalPlayer();
		if ( player is null || !player.IsValid() ) return;
		var inventory = player.Components.Get<PlayerInventory>( FindMode.EverythingInSelfAndDescendants );
		var weapon = inventory is null ? null : inventory.ActiveWeapon;
		if ( weapon is null || !weapon.IsValid() || weapon is ScreenWeapon ) return;
		if ( RealTime.Now >= _noticeAt && (Input.Down( "attack1" ) || Input.Down( "attack2" )) )
		{
			_noticeAt = RealTime.Now + 3f;
			Sandbox.Platform.Chat.AddText( "You can't use this weapon in this area." );
		}
		Input.Clear( "attack1" );
		Input.Clear( "attack2" );
		weapon.SetNextFire( 0.25f );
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
