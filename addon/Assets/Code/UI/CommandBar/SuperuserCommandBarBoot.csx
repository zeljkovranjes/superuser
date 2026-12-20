/// <summary>
/// Gives every machine playing a game scene its command bar object (<see cref="SuperuserCommandBar.Ensure"/>), checked
/// at the start of each scene tick until it exists. An interface the engine calls, not a frame listener: a script
/// reload breaks the delegates the engine holds (Listen callbacks), never an interface call. Holds only the object it made.
/// </summary>
public sealed class SuperuserCommandBarBoot : GameObjectSystem, Component.ISceneStage
{
	GameObject _holder;

	public SuperuserCommandBarBoot( Scene scene ) : base( scene )
	{
	}

	public void Start()
	{
		if ( !Scene.WantsSystemScene )
		{
			if ( _holder.IsValid() ) _holder.Destroy();
			_holder = null;
			return;
		}
		// The platform reads the same action later in the frame. Use the existing boot system:
		// a newly registered scene system cannot join a game already running during hot reload.
		if ( Scene == Game.ActiveScene && !Networking.IsDedicatedServer )
		{
			var chat = Scene.Get<SBChatScreen>();
			if ( chat is not null && !chat.Passive && !chat.GameObject.IsDestroyed ) chat.HandleInput();
		}
		// Scenes made for a moment (a dupe's icon render ticks 0.9 s) never get a bar: it boots when the menu does
		if ( _holder.IsValid() || SuperuserHost.IsEditing( Scene ) || Time.Now < SuperuserMenuBoot.SettleSeconds ) return;
		_holder = SuperuserCommandBar.Ensure( Scene );
	}

	public void End()
	{
	}
}
