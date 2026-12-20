/// <summary>Command forms and context menus live on the root layer, not below the module's own panel.</summary>
public sealed class SBPageGuard : Sandbox.UI.Panel
{
	SuperuserMenuRoot _root;
	SuperuserCommandForm _form;
	SuperuserContextMenu _context;
	SBViewWire _source;
	int _dataVersion;
	int _version;
	int _access;

	public SBPageGuard( SuperuserMenuRoot root, SuperuserCommandForm form, SuperuserContextMenu context, SBViewWire source )
	{
		Style.Position = Sandbox.UI.PositionMode.Absolute;
		_root = root;
		_source = source;
		_dataVersion = root.Data.Version();
		_form = form;
		_context = context;
		_version = root.Data.ViewVersion;
		_access = root.Data.LogAccessVersion;
	}

	public override void Tick()
	{
		base.Tick();
		if ( _dataVersion == _root.Data.Version() ) return;
		_dataVersion = _root.Data.Version();
		var stale = _version != _root.Data.ViewVersion;
		_version = _root.Data.ViewVersion;
		if ( _access != _root.Data.LogAccessVersion || stale && (_source is null || !SBPageActions.Current( _root.Data, _source )) )
		{
			if ( _context is not null ) _context.Close();
			if ( _form is not null && _form.IsOpen ) _form.Close();
			return;
		}
		if ( _form is not null ) _form.Refresh();
	}
}
