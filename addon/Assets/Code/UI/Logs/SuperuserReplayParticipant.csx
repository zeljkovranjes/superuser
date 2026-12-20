/// <summary>One player in a private rendering pass. Never draw an actor before they arrived or past their final sample.</summary>
public sealed class SuperuserReplayParticipant
{
	public SuperuserReplayClip Clip { get; private set; }
	public SuperuserReplayActor Actor { get; private set; }
	public SuperuserReplayPropView Prop { get; private set; }
	public Sandbox.UI.Label Label { get; private set; }
	public Color Tint { get; private set; }
	public bool Visible { get; private set; }
	public string Title { get; private set; }
	bool _main;

	public SuperuserReplayParticipant( Scene scene, SuperuserReplayClip clip, Sandbox.UI.Panel parent, bool main )
	{
		Clip = clip;
		_main = main;
		Tint = main ? new Color( 1f, 0.31f, 0.36f ) : clip.Victim ? new Color( 0.28f, 1f, 0.58f ) : new Color( 0.55f, 0.8f, 1f );
		Actor = new SuperuserReplayActor( scene, clip, Tint );
		Prop = new SuperuserReplayPropView( scene, clip.Props );
		Title = SuperuserLocale.Text( main ? "Subject" : clip.Victim ? "Victim" : "Nearby" ) + "  /  " + clip.Name;
		Label = SuperuserText.Clip( parent.AddChild( new Sandbox.UI.Label( Title ) ) );
		Label.AddClass( "replay-id" );
		Label.Style.FontColor = Tint;
	}

	public void Seek( float time )
	{
		var local = time - Clip.Offset;
		Visible = _main || (local >= 0f && local <= Clip.Duration + 0.125f);
		if ( !Visible ) { Label.AddClass( "hidden" ); return; }
		// Also restore the hand-relative gun pose when only the camera moved.
		Clip.Seek( local );
	}

	public void Present()
	{
		if ( !Visible ) return;
		Actor.Present();
		Prop.Present();
	}

	public void Hide()
	{
		Actor.Hide();
		Prop.Hide();
	}

	public void Release()
	{
		Actor.Release();
		Prop.Release();
	}
}
