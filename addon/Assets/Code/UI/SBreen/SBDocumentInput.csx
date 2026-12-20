/// <summary>Keep document clicks, wheel and mouse look out of gameplay before player controllers run.</summary>
public sealed class SBDocumentInput : GameObjectSystem, Component.ISceneStage
{
	public SBDocumentScreen Reader;

	public SBDocumentInput( Scene scene ) : base( scene ) { }

	public void Start()
	{
		if ( Reader is null ) return;
		if ( !Reader.IsValid() || Reader.GameObject.IsDestroyed ) { Reader = null; return; }
		Reader.HandleInput();
	}

	public void End() { }
}
