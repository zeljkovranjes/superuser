/// <summary>Lifetime of one screen surface or one game-attached tag. No work is scheduled for clean, static HUDs.</summary>
public sealed class SBGuiMount
{
	public SBGuiApp App;
	public SBGuiRun Run;
	public SBGuiView View;
	public Sandbox.UI.Panel Parent;
	public bool External;
	public bool Wanted, Open, Menu;
	SBWindowLimit _transitions = new SBWindowLimit( 4, 1 );
	public bool Active => Open && Wanted && View is not null && View.IsValid() && !View.Suspended && !App.Blocked && !App.Failed && Run.Tree.Ordered.Count > 0;

	public SBGuiMount( SBGuiApp app, SBGuiSurface surface, Sandbox.UI.Panel parent, string subject )
	{
		App = app;
		Run = new SBGuiRun( app.Program, surface, app.State, app.Reader );
		Run.Subject = subject;
		Parent = parent;
		External = parent is not null;
		Wanted = External || surface.Layer == "hud";
	}

	public void Request( bool visible, bool gesture )
	{
		if ( visible && !App.Interaction.CanShow( Run.Surface ) ) return;
		if ( visible != Wanted ) Run.GestureOpen = visible && gesture;
		Wanted = visible;
	}

	public bool Event( string name, string id, string value )
	{
		if ( !App.InputAllowed || name != "gui.key" && !Active ) return false;
		if ( SBGuiInteraction.Direct( name, id ) ) App.Gesture();
		return App.Enqueue( this, name, SBDataValue.Text( Run.Surface.Id ), SBDataValue.Text( id ), SBDataValue.Text( value ) );
	}

	public bool Idle( double now ) => Open == Wanted && Run.Effects.Count == 0
		&& (!Open || !View.Suspended && !View.WaitingFocus && Run.Focus is null && !Run.Due( now ));

	public void Escape()
	{
		Run.GestureOpen = false;
		Run.Focus = null;
		Run.Effects.Clear();
		if ( Run.Surface.Layer == "panel" ) Wanted = false;
		if ( !Open || View is null || !View.IsValid() ) return;
		if ( Run.Surface.Id == App.Program.Gui.ChatSurface ) Event( "gui.key", "cancel", "" );
		View.Release();
		if ( !Wanted ) View.Suspend();
	}

	public void Tick( Sandbox.UI.Panel root, double now )
	{
		if ( App.Blocked )
		{
			if ( View is not null ) View.Suspend();
			return;
		}
		if ( Run.Effects.Count > 0 ) App.Flush( this, now );
		if ( App.Failed ) return;
		if ( !Wanted && !Open ) return;
		if ( Open != Wanted )
		{
			if ( !Run.GestureOpen && !_transitions.Allow( now ) )
			{
				if ( !Wanted ) View.Suspend();
				return;
			}
			Open = Wanted;
			if ( Open && View is null ) View = (Parent ?? root).AddChild( new SBGuiView( this ) );
			Run.Now( now );
			Run.Fire( Open ? "gui.open" : "gui.close", SBDataValue.Text( Run.Surface.Id ) );
			Run.Dirty = true;
			App.Flush( this, now );
			if ( App.Failed ) return;
			if ( !Open ) View.Suspend();
		}
		if ( !Open || !Wanted || App.Blocked ) return;
		View.Resume();
		if ( Run.Render( now ) ) View.Reconcile();
		if ( Run.Effects.Count > 0 ) App.Flush( this, now );
		if ( !App.Failed && (Run.Focus is not null || View.WaitingFocus) ) View.FocusEntry();
	}

	public void Remove()
	{
		Run.Closed = true;
		if ( View is null || !View.IsValid() ) return;
		View.Release();
		View.Delete( true );
	}
}
