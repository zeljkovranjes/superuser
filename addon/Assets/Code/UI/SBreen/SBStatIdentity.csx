/// <summary>The provider resolves an opaque icon id. Neither a script nor a profile supplies an image URL.</summary>
public sealed class SBStatIdentity : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _thumb;
	Sandbox.UI.Label _fallback;
	Sandbox.UI.Label _name;
	Sandbox.UI.Label _id;
	Sandbox.UI.Label _mark;
	SBStatWorkspace _waiting;
	public SBStatItem Item { get; private set; }

	public SBStatIdentity()
	{
		AddClass( "stat-identity" );
		_thumb = AddChild<Sandbox.UI.Panel>( "stat-thumb" );
		_fallback = SuperuserIcons.Add( _thumb, "module" );
		var caption = AddChild<Sandbox.UI.Panel>( "stat-caption" );
		_name = SuperuserText.Clip( SBRegistryRow.Plain( caption, "stat-name", "" ) );
		_id = SuperuserText.Clip( SBRegistryRow.Plain( caption, "stat-id", "" ) );
		_mark = SuperuserIcons.Add( this, "edit" );
		_mark.AddClass( "stat-modified" );
	}

	public void Show( SBStatWorkspace owner, SBStatItem item )
	{
		_mark.SetClass( "hidden", item is null || !owner.Modified( item ) );
		if ( Item == item ) return;
		Item = item;
		_name.Text = item is null ? "" : item.Name;
		_id.Text = item is null ? "" : item.Id;
		_thumb.Style.BackgroundImage = null;
		_waiting = null;
		if ( item is not null ) Resolve( owner );
	}

	void Resolve( SBStatWorkspace owner )
	{
		var resolve = owner.Thumbnail;
		Texture image = resolve is null || string.IsNullOrEmpty( Item.Icon ) ? null : resolve( Item.Icon );
		_waiting = image is null && resolve is not null && SBWeaponHost.LoadingImage( Item.Icon ) ? owner : null;
		var ready = image is not null && image.IsValid() && !image.IsError;
		if ( ready ) _thumb.Style.SetBackgroundImage( image );
		_fallback.SetClass( "hidden", ready );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _waiting is not null && IsVisible && !SBWeaponHost.LoadingImage( Item.Icon ) ) Resolve( _waiting );
	}
}
