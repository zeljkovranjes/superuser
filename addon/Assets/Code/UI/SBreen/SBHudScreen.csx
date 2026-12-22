/// <summary>Local, below chat and menus. Only host-approved slots exist, with no hit targets or focusable children.</summary>
public sealed class SBHudScreen : PanelComponent
{
	SBHub _hub;
	SuperuserHost _host;
	SBHudState _state = new SBHudState();
	SBHudReadout _readout;
	SBHudLabels _labels;
	Sandbox.UI.Panel _messages;
	Sandbox.UI.Panel _meters;
	SBHudStrip _banner;
	SBHudStrip _notice;
	SBHudMeter _health;
	SBHudMeter _armor;
	SBHudMeter _ammo;

	public static SBHudScreen Create( SBHub hub )
	{
		var holder = hub.Scene.CreateObject( false );
		holder.Name = "Superuser HUD";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		holder.NetworkMode = NetworkMode.Never;
		holder.Components.Create<ScreenPanel>().ZIndex = SBChatLayout.Layer - 1;
		var screen = holder.Components.Create<SBHudScreen>();
		screen._hub = hub;
		holder.Enabled = true;
		return screen;
	}

	public void Apply( SBHudPacket packet )
	{
		_state.Apply( packet, RealTime.NowDouble );
		if ( _state.Empty ) GameObject.Destroy();
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		SuperuserUiRoot.Prepare( Panel );
		SuperuserTooltip.Suppress( Panel );
		Panel.Style.Position = PositionMode.Absolute;
		Panel.Style.Width = Length.Percent( 100 );
		Panel.Style.Height = Length.Percent( 100 );
		Panel.Style.AlignItems = Align.Center;
		Panel.Style.FlexDirection = FlexDirection.Column;
		Panel.Style.PointerEvents = PointerEvents.None;
		_messages = Panel.AddChild<Sandbox.UI.Panel>();
		_messages.Style.FlexDirection = FlexDirection.Column;
		_messages.Style.AlignItems = Align.Center;
		_messages.Style.Width = Length.Percent( 88 );
		_messages.Style.MaxWidth = Length.Pixels( 540 );
		_messages.Style.MarginTop = Length.Pixels( 68 );
		_messages.Style.PointerEvents = PointerEvents.None;
	}

	protected override void OnUpdate()
	{
		_state.Expire( RealTime.NowDouble );
		if ( _state.Empty || !_hub.IsValid() || _hub.GameObject.IsDestroyed ) GameObject.Destroy();
	}

	protected override void OnPreRender()
	{
		if ( _messages is null || GameObject.IsDestroyed ) return;
		if ( _host is null || !_host.IsValid() ) _host = SuperuserHost.Find( Scene );
		var visible = _host is not null && !SBGuiPreferences.Hidden() && !Game.IsPaused && !Game.IsMainMenuVisible && !Game.IsOnMenu;
		Show( Panel, visible );
		if ( !visible ) return;
		if ( _state.Banner is not null && _banner is null ) _banner = _messages.AddChild( new SBHudStrip( true ) );
		if ( _state.Notice is not null && _notice is null ) _notice = _messages.AddChild( new SBHudStrip( false ) );
		if ( _banner is not null ) _banner.Present( _state.Banner );
		if ( _notice is not null ) _notice.Present( _state.Notice );

		var tags = _state.Names || _state.Badges.Count > 0;
		var meters = _state.Options & 7;
		if ( !tags && meters == 0 )
		{
			if ( _meters is not null ) Show( _meters, false );
			if ( _labels is not null ) _labels.Hide();
			return;
		}
		if ( _readout is null && _host.Adapter is not null ) _readout = _host.Adapter.ScriptHud();
		var live = _readout is not null && _readout.Sample( Scene );
		if ( live && meters != 0 ) Meters( meters );
		else if ( _meters is not null ) Show( _meters, false );
		if ( tags && (live || _readout is null) )
		{
			_labels ??= new SBHudLabels( Panel, _host );
			_labels.Present( _state );
		}
		else if ( _labels is not null ) _labels.Hide();
	}

	void Meters( int mask )
	{
		if ( _meters is null )
		{
			_meters = Panel.AddChild<Sandbox.UI.Panel>();
			_meters.Style.Position = PositionMode.Absolute;
			_meters.Style.Bottom = Length.Percent( 9 );
			_meters.Style.Width = Length.Percent( 100 );
			_meters.Style.JustifyContent = Justify.Center;
			_meters.Style.PointerEvents = PointerEvents.None;
		}
		Show( _meters, true );
		var hp = _readout.Vitals && (mask & 1) != 0;
		var armor = _readout.Vitals && (mask & 2) != 0 && _readout.Armor > 0;
		var ammo = _readout.Ammunition && (mask & 4) != 0;
		if ( hp && _health is null ) _health = _meters.AddChild( new SBHudMeter( "HP" ) );
		if ( armor && _armor is null ) _armor = _meters.AddChild( new SBHudMeter( "AP" ) );
		if ( ammo && _ammo is null ) _ammo = _meters.AddChild( new SBHudMeter( "AMMO" ) );
		if ( _health is not null ) _health.Present( hp, _readout.Health, _readout.MaxHealth, -1, -1 );
		if ( _armor is not null ) _armor.Present( armor, _readout.Armor, _readout.MaxArmor, -1, -1 );
		if ( _ammo is not null ) _ammo.Present( ammo, _readout.Ammo, _readout.ClipSize, _readout.Reserve, _readout.Secondary );
	}

	public static void Show( Sandbox.UI.Panel panel, bool visible )
	{
		var mode = visible ? DisplayMode.Flex : DisplayMode.None;
		if ( panel.Style.Display != mode ) panel.Style.Display = mode;
	}

	public static Sandbox.UI.Label Words( Sandbox.UI.Panel parent, string text )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( text ) );
		label.IsRich = false;
		label.Style.PointerEvents = PointerEvents.None;
		return label;
	}
}
