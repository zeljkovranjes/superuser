/// <summary>A game HUD below the command bar and admin menu. No fullscreen input layer.</summary>
public sealed class SBChatScreen : PanelComponent
{
	public SBChatView View { get; private set; }

	public static SBChatScreen CreateIn( Scene scene )
	{
		var holder = scene.CreateObject( true );
		holder.Name = "Superuser Chat";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		holder.NetworkMode = NetworkMode.Never;
		// Sandbox's map cleanup would remove it otherwise, with every message in it
		Superuser.Own( holder );
		holder.Components.Create<ScreenPanel>().ZIndex = SBChatLayout.Layer;
		return holder.Components.Create<SBChatScreen>();
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		SuperuserUiRoot.Prepare( Panel );
		SuperuserTooltip.Suppress( Panel );
		Panel.Style.Position = Sandbox.UI.PositionMode.Absolute;
		Panel.Style.Width = Sandbox.UI.Length.Percent( 100f );
		Panel.Style.Height = Sandbox.UI.Length.Percent( 100f );
		Panel.Style.PointerEvents = Sandbox.UI.PointerEvents.None;
		View = Panel.AddChild( new SBChatView() );
		View.ScreenOwner = this;
	}

	public static bool IsTyping( Scene scene )
	{
		var screen = scene.Get<SBChatScreen>();
		if ( screen is not null && screen.View is not null && screen.View.Typing ) return true;
		var gui = scene.Get<SBGuiScreen>();
		return gui is not null && gui.Hub.IsValid() && gui.Hub.Gui.Typing;
	}

	public bool Busy()
	{
		if ( !Sandbox.Platform.Chat.Enabled || Game.IsMainMenuVisible || Game.IsOnMenu || Game.IsPaused ) return true;
		var menu = Scene.Get<SuperuserMenu>();
		if ( menu is not null && menu.IsOpen ) return true;
		var bar = Scene.Get<SuperuserCommandBar>();
		return bar is not null && bar.IsOpen;
	}

	public void HandleInput()
	{
		if ( View is null || View.IsDeleting || View.Parent is null || !View.Configured ) return;
		var gui = Scene.Get<SBGuiScreen>();
		if ( gui is not null && gui.Hub.IsValid() && gui.Hub.Gui.Replaces( "chat" ) ) return;
		var action = Input.Pressed( "chat" );
		var enter = Input.Keyboard.Pressed( "enter" ) || Input.Keyboard.Pressed( "pad_enter" );
		if ( !View.Typing )
		{
			var shortcut = !action && !Mouse.Visible && (enter || Input.Keyboard.Pressed( "y" ) || Input.Keyboard.Pressed( "u" ))
				&& !Input.Keyboard.Down( "ctrl" ) && !Input.Keyboard.Down( "alt" );
			if ( !action && !shortcut || !View.CanOpen() || Input.EscapePressed || View.JustClosed ) return;
			View.Begin();
		}
		else if ( Busy() ) { View.Dismiss(); return; }
		if ( action || enter )
		{
			Input.Clear( "chat" );
			Input.ReleaseAction( "chat" );
		}

		// The cursor belongs to chat even while the entry gives focus to a grip or menu.
		// UI wheel events are independent of the game's weapon-selection axis.
		Input.AnalogLook = Angles.Zero;
		Input.MouseWheel = Vector2.Zero;
		Input.Clear( "attack1" );
		Input.Clear( "attack2" );
		if ( Input.EscapePressed || Input.Keyboard.Pressed( "escape" ) ) View.CancelInput();
	}
}
