/// <summary>A local, mouse-transparent reminder of whom the host let us spectate, also read by player menus.</summary>
public sealed class SuperuserSpectateHud : PanelComponent
{
	string _steamId;
	string _name;
	int _localeVersion;

	public static bool Watching( string steamId )
	{
		var hud = Game.ActiveScene.Get<SuperuserSpectateHud>();
		return hud is not null && !hud.GameObject.IsDestroyed && hud._steamId == steamId;
	}

	public static SuperuserSpectateHud Create( Scene scene, string steamId, string name )
	{
		var holder = scene.CreateObject( false );
		holder.Name = "Superuser spectating";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		holder.Components.Create<ScreenPanel>().ZIndex = 150;
		var hud = holder.Components.Create<SuperuserSpectateHud>();
		hud._steamId = steamId;
		hud._name = name;
		holder.Enabled = true;
		return hud;
	}

	protected override void OnTreeFirstBuilt()
	{
		Panel.Style.Position = PositionMode.Absolute;
		Panel.Style.Left = Length.Percent( 0f );
		Panel.Style.Bottom = Length.Percent( 16f );
		Panel.Style.Width = Length.Percent( 100f );
		Panel.Style.JustifyContent = Justify.Center;
		Panel.Style.PointerEvents = PointerEvents.None;
		Fill();
	}

	// The menu can change the language meanwhile
	protected override void OnUpdate()
	{
		if ( Panel is null || Panel.ChildrenCount == 0 || SuperuserLocale.Version() == _localeVersion ) return;
		Panel.DeleteChildren( true );
		Fill();
	}

	void Fill()
	{
		_localeVersion = SuperuserLocale.Version();
		var chip = Panel.AddChild<Sandbox.UI.Panel>();
		chip.Style.FlexDirection = FlexDirection.Row;
		chip.Style.AlignItems = Align.Center;
		chip.Style.BackgroundColor = new Color( 0.07f, 0.075f, 0.086f, 0.9f );
		chip.Style.PaddingLeft = Length.Pixels( 12f );
		chip.Style.PaddingRight = Length.Pixels( 12f );
		chip.Style.PaddingTop = Length.Pixels( 6f );
		chip.Style.PaddingBottom = Length.Pixels( 6f );
		chip.Style.FontFamily = SuperuserLocale.NeedsCjkFont() ? "Superuser CJK" : "Gothic A1";
		chip.Style.FontSize = Length.Pixels( 15f );
		var icon = SuperuserIcons.Add( chip, "eye" );
		icon.Style.FontFamily = "Superuser Icons";
		icon.Style.FontColor = new Color( 0.88f, 0.66f, 0.29f );
		icon.Style.MarginRight = Length.Pixels( 6f );
		var name = chip.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Spectating" ) + " " + _name ) );
		name.Style.Set( "white-space", "nowrap" );
		name.Style.Set( "overflow", "hidden" );
		name.Style.Set( "text-overflow", "ellipsis" );
		name.Style.MaxWidth = Length.Pixels( 320f );
		name.Style.FontColor = Color.White;
		var hint = chip.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Jump or /unspectate to stop" ) ) );
		hint.Style.MarginLeft = Length.Pixels( 16f );
		hint.Style.FontColor = new Color( 0.75f, 0.76f, 0.79f );
	}
}
