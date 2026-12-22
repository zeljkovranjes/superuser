/// <summary>Capture the clicked object, not a selection that might change while a menu is open.</summary>
public sealed class SBMenuChoice
{
	public SBMenuService Service;
	public string Module;
	public Guid Token;
	public int Slot;
	public string Kind;
	public string Label;
	public string Id;
	public string Group;
	public string Icon;
	public GameObject Target;
	public Sandbox.UI.Panel Page;
	public bool Selected;
	public bool Granted;
	public float Asked;
	public string Key;
	public bool Conflict;

	public void Click()
	{
		if ( Service.Hub is null || Service.Hub.Gui.Suspended || !Service.Choices.Contains( this ) ) return;
		if ( Kind == "menu.context" && (!Target.IsValid() || Target.IsDestroyed) ) return;
		if ( Kind == "bind.key" && (Conflict || !SBBindClient.Available( Key )) ) return;
		Asked = RealTime.Now;
		Service.Ask( Module, Slot, Token, Target );
	}

	public void Approve()
	{
		if ( Service.Hub.Gui.Suspended || RealTime.Now - Asked > 3f ) return;
		if ( Kind == "bind.key" && !Conflict && SBBindClient.Available( Key ) ) Service.Hub.Gui.Key( Module, Id );
		if ( Kind == "menu.tab" && Selected ) Granted = true;
	}

	public void Display( bool active )
	{
		if ( !active ) { Selected = false; Granted = false; return; }
		if ( !Selected || !Granted && RealTime.Now - Asked > 3f ) { Selected = true; Click(); }
		if ( Granted && Page is not null && Page.IsValid() ) Service.Hub.Gui.Place( Module, Id, "", Page );
	}

	public void ChangeKey() => Service.Binds.Capture( this );
	public void Disable() => Service.Binds.Set( this, "" );
	public void DefaultKey() => Service.Binds.Set( this, Group );
}
