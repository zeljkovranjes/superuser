using Sandbox;
using System.Linq;

public sealed class YardRules : GameObjectSystem<YardRules>, Component.INetworkListener, ISceneStartup
{
	public YardRules( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostInitialize()
	{
		if ( !Networking.IsActive )
			Networking.CreateLobby( new Sandbox.Network.LobbyConfig { Hidden = true, MaxPlayers = 4, Name = "Signal Yard" } );
		var floor = new GameObject( true, "Yard floor" );
		floor.WorldPosition = new Vector3( 0, 0, -10 );
		var collider = floor.Components.Create<BoxCollider>();
		collider.Scale = new Vector3( 1000, 1000, 20 );
		collider.Static = true;
		floor.NetworkSpawn();
	}

	void ISceneStartup.OnClientInitialize()
	{
		var ui = new GameObject( true, "Yard screen" );
		ui.NetworkMode = NetworkMode.Never;
		ui.WorldPosition = new Vector3( -260, 0, 50 );
		ui.Components.Create<CameraComponent>().BackgroundColor = new Color( 0.06f, 0.12f, 0.18f );
		ui.Components.Create<ScreenPanel>();
		ui.Components.Create<YardVitals>();
		ui.Components.Create<YardAmmo>();
		ui.Components.Create<YardScoreboard>();
	}

	void Component.INetworkListener.OnActive( Connection client )
	{
		if ( !Networking.IsHost || client.IsDedicatedServer ) return;
		var body = new GameObject( true, "Radio operator" );
		body.Tags.Add( Scene.GetAllComponents<YardHealth>().Count() % 2 == 0 ? "team-amber" : "team-teal" );
		var controller = body.Components.Create<PlayerController>();
		controller.UseInputControls = false;
		controller.UseCameraControls = false;
		body.Components.Create<YardHealth>();
		var pack = body.Components.Create<BaseInventoryComponent>();
		body.NetworkSpawn( client );
		var pulse = Weapon( pack, "Pulse emitter", 12, 0 );
		Weapon( pack, "Relay rifle", 24, 1 );
		pack.Switch( pulse, true );
	}

	static BaseCombatWeapon Weapon( BaseInventoryComponent pack, string name, int capacity, int slot )
	{
		var item = new GameObject( true, name );
		BaseCombatWeapon weapon = slot == 0 ? item.Components.Create<PulseEmitter>() : item.Components.Create<RelayRifle>();
		weapon.ClipMaxSize = capacity;
		item.NetworkSpawn( pack.Network.Owner );
		pack.Add( weapon, slot );
		weapon.Clip1 = capacity;
		return weapon;
	}
}

public sealed class PulseEmitter : BaseCombatWeapon { }
public sealed class RelayRifle : BaseCombatWeapon { }

public sealed class YardHealth : Component, Component.IDamageable
{
	[Property, Sync( SyncFlags.FromHost )] public float Health { get; set; } = 82;
	[Property] public float MaxHealth { get; set; } = 100;
	[Property, Sync( SyncFlags.FromHost )] public int Signal { get; set; } = 17;
	public void OnDamage( in DamageInfo damage ) { if ( Networking.IsHost ) Health = System.Math.Max( 0, Health - damage.Damage ); }

	protected override void OnUpdate()
	{
		if ( !Networking.IsHost || Network.Owner is not { } owner ) return;
		var pack = GetComponent<BaseInventoryComponent>();
		if ( owner.Pressed( "SwapTransmitter" ) ) pack.Switch( pack.Items.FirstOrDefault( i => i != pack.ActiveItem ), true );
		if ( owner.Pressed( "Pulse" ) && pack.ActiveItem is BaseCombatWeapon gun && gun.Clip1 > 0 ) { gun.Clip1--; Signal++; }
	}
}

public sealed class RelayTower : Component
{
	protected override void OnStart()
	{
		if ( !Networking.IsHost ) return;
		var collider = Components.Create<BoxCollider>();
		collider.Scale = new Vector3( 20, 20, 120 );
		collider.Static = true;
	}
}
