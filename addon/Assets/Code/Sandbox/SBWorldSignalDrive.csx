/// <summary>Sandbox's release method is internal. Its drive update performs the full teardown, including prior noclip tags.
/// Only borrow the drive setting for an exclusive drive and an administrator who may edit server settings.</summary>
public sealed class SBWorldSignalDrive : Component
{
	DrivenProp _drive;
	int _frames;
	bool _borrowed;

	public static SuperuserCommandResult Begin( SBWorldSignalSandbox view, Connection target )
	{
		var player = Player.FindForConnection( target );
		var go = player is null || !player.IsValid() ? null : player.Driving;
		var drive = !view.Objects.Visible( go ) ? null : go.Components.Get<DrivenProp>();
		if ( drive is null || !drive.Active || drive.Driver != player || player.Network.Owner != target ) return SuperuserCommandResult.Refused( "nochange", "No active prop drive." );
		if ( !Player.AllowDrive || Permissions.Has( target, Player.DriveProps ) || view.Host.Components.Get<SBWorldSignalDrive>() is not null )
			return SuperuserCommandResult.Refused( "conflict", "This drive cannot be released through Sandbox at present." );
		foreach ( var other in go.Scene.GetAllComponents<DrivenProp>() )
			if ( other != drive ) return SuperuserCommandResult.Refused( "conflict", "Another player is driving. No drives were interrupted." );
		var release = view.Host.Components.Create<SBWorldSignalDrive>();
		release.Flags = release.Flags | ComponentFlags.NotNetworked | ComponentFlags.NotSaved;
		view.Release = release;
		release._drive = drive;
		release._borrowed = true;
		Player.AllowDrive = false;
		return SuperuserCommandResult.Success( "Requested Sandbox drive release." );
	}

	protected override void OnUpdate()
	{
		if ( !_borrowed || !_drive.IsValid() || ++_frames >= 3 ) End();
	}

	void Restore()
	{
		if ( !_borrowed ) return;
		_borrowed = false;
		if ( Networking.IsHost && !Player.AllowDrive ) Player.AllowDrive = true;
	}

	public void End() { Restore(); Destroy(); }
	protected override void OnDestroy() => Restore();
}
