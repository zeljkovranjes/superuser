/// <summary>Trusted native command confirmation on a native surface; it never parents module widgets.</summary>
public sealed class SBGuiReview : PanelComponent
{
	SBHub _hub;
	SuperuserMenu _menu;
	Guid _ticket;
	string _title, _body, _module, _arguments;
	float _until;
	SuperuserButton _run;
	SBGuiConsent _consent = new SBGuiConsent();
	SuperuserModal _modal;

	public static void Show( SBHub hub, Guid ticket, string module, string command, string arguments ) =>
		Present( hub, ticket, module, command, arguments, false );

	public static void InPerformance( JsonObject prompt )
	{
		var hub = Game.ActiveScene.Get<SBHub>();
		if ( !hub.IsValid() ) return;
		Present( hub, Guid.Parse( prompt["confirm"].ToString() ), prompt["module"].ToString(), prompt["command"].ToString(), prompt["description"].ToString(), true );
	}

	static void Present( SBHub hub, Guid ticket, string module, string command, string arguments, bool inPerformance )
	{
		if ( !SuperuserHost.HasLocalPlayer() || ticket == Guid.Empty || !SBParser.IsId( module ) || !SuperuserKey.IsValid( command ) || arguments is null || arguments.Length > 1024 ) return;
		var scene = hub.Scene;
		var menu = scene.Get<SuperuserMenu>();
		if ( scene.Get<SBGuiReview>() is not null || inPerformance != (menu?.IsOpen == true) || scene.GetSystem<SBDocumentInput>()?.Reader is not null )
		{
			Answer( hub, ticket, false );
			return;
		}
		var holder = scene.CreateObject( false );
		holder.Name = "Superuser command review";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		holder.NetworkMode = NetworkMode.Never;
		holder.Components.Create<ScreenPanel>().ZIndex = 410;
		var review = holder.Components.Create<SBGuiReview>();
		review._hub = hub;
		if ( inPerformance ) review._menu = menu;
		review._ticket = ticket;
		review._title = "Run /" + module + "." + command + "?";
		review._module = "Module: " + module;
		var split = arguments.IndexOf( "\n\n" );
		review._body = split < 0 ? arguments : arguments.Substring( 0, split );
		review._arguments = split < 0 ? "" : arguments.Substring( split + 2 );
		review._until = RealTime.Now + 30f;
		hub.Gui.Suspended = true;
		holder.Enabled = true;
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		SuperuserUiRoot.Prepare( Panel );
		Panel.Style.Position = PositionMode.Absolute;
		Panel.Style.Width = Length.Percent( 100 );
		Panel.Style.Height = Length.Percent( 100 );
		Panel.Style.PointerEvents = PointerEvents.All;
		// The open menu owns pointer focus. Mount on its trusted modal stack, never a module panel.
		if ( _menu is not null ) Panel.Style.PointerEvents = PointerEvents.None;
		_modal = SuperuserModal.Open( _menu is null ? Panel : _menu.Root, "md", _title, _module );
		_modal.AddClass( "confirm" );
		Plain( _modal.Body, _body );
		if ( _arguments != "" )
		{
			Plain( _modal.Body, "Text from the module" );
			var block = _modal.Body.AddChild<Sandbox.UI.Panel>( "module-arguments" );
			block.Style.Set( "background-color", "#191e29" );
			block.Style.Set( "padding", "12px" );
			Plain( block, _arguments );
		}
		System.Action cancel = _modal.Close;
		System.Action confirm = Confirm;
		_modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		_run = _modal.AddAction( SuperuserLocale.Text( "Run" ), "destructive danger", confirm );
		_run.SetEnabled( false, "Read the action, then move the pointer onto Run." );
	}

	static void Plain( Sandbox.UI.Panel parent, string text )
	{
		var label = parent.AddChild( new Sandbox.UI.Label() );
		label.Tokenize = false;
		label.IsRich = false;
		label.Text = text;
		label.AddClass( "modal-text" );
	}

	static void Answer( SBHub hub, Guid ticket, bool run )
	{
		if ( !hub.IsValid() || ticket == Guid.Empty ) return;
		if ( SuperuserHost.IsHostMachine() ) SuperuserCommandRunner.ConfirmModule( hub, Connection.Local, ticket, run );
		else hub.GuiConfirm( ticket, run );
	}

	// Mouse.Position advances before HasHovered in an update. Sample geometry and motion together.
	bool OverRun( Vector2 point )
	{
		if ( _run.Box is null ) return false;
		var rect = _run.Box.Rect;
		return point.x >= rect.Left && point.x < rect.Right && point.y >= rect.Top && point.y < rect.Bottom;
	}

	void Confirm()
	{
		if ( !_consent.Enabled || !_run.HasHovered || !OverRun( Mouse.Position ) || _modal.Layer.IsClosing ) return;
		_modal.Close();
		var token = _ticket;
		_ticket = Guid.Empty;
		Answer( _hub, token, RealTime.Now < _until );
	}

	void Dismiss()
	{
		if ( _modal is not null && _modal.IsValid() && !_modal.Layer.IsClosing ) _modal.Close();
		Answer( _hub, _ticket, false );
		_ticket = Guid.Empty;
		GameObject.Destroy();
	}

	protected override void OnUpdate()
	{
		if ( !_hub.IsValid() || _menu is not null && (!_menu.IsValid() || !_menu.IsOpen) || RealTime.Now >= _until || _modal is not null && (!_modal.IsValid() || _modal.Layer.IsClosing) ) { Dismiss(); return; }
		if ( _run is not null && _run.IsValid() )
		{
			var point = Mouse.Position;
			var visible = _run.IsVisible && _modal.Opacity >= 0.95f && _run.Box is not null && _run.Box.Rect.Width > 0f && _run.Box.Rect.Height > 0f;
			var enabled = _consent.Update( RealTime.NowDouble, visible, OverRun( point ), point.x, point.y );
			if ( enabled != _run.AcceptsFocus ) _run.SetEnabled( enabled, enabled ? "" : "Read the action, then move the pointer onto Run." );
		}
		Input.AnalogLook = Angles.Zero;
		Input.MouseWheel = Vector2.Zero;
		Input.Clear( "attack1" );
		Input.Clear( "attack2" );
		if ( Input.EscapePressed || Input.Keyboard.Pressed( "escape" ) ) { Input.EscapePressed = false; Dismiss(); }
	}
}
