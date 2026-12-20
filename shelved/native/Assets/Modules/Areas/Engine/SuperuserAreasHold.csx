/// <summary>
/// At the start of each scene tick, on every machine, before the player's controller reads input: the area builder
/// takes its keys (left and right click, use, reload, Esc) so they don't also fire the player's weapon, and noclip is held
/// in areas that keep players out of it.
/// </summary>
public sealed class SuperuserAreasHold : GameObjectSystem, Component.ISceneStage
{
	const float FindSeconds = 1f;

	SuperuserAreasNet _net;
	float _lookedAt = -100f;

	public SuperuserAreasHold( Scene scene ) : base( scene )
	{
	}

	public void Start()
	{
		if ( Scene.IsEditor ) return;
		if ( (_net is null || !_net.IsValid()) && RealTime.Now - _lookedAt >= FindSeconds )
		{
			_lookedAt = RealTime.Now;
			_net = SuperuserAreasNet.Find( Scene );
		}

		if ( _net is null || !_net.IsValid() ) return;
		_net.Hold();
	}

	public void End()
	{
	}
}
