public sealed class SBTagLease
{
	public SBTagSpec Spec;
	public SBInstance Script;
	public string Gate;
	public Connection Owner;
	public GameObject Prop;
	public double Until;
	public HashSet<Guid> Recipients = new HashSet<Guid>();

	public bool Valid( SuperuserHost host )
	{
		if ( host.State != Script.State || !Script.Enabled( Gate ) || RealTime.NowDouble >= Until ) return false;
		if ( Spec.Kind == "tag.world" ) return true;
		if ( SBMotion.Visible( Script, Owner ) != Spec.Subject ) return false;
		return Spec.Kind == "tag.player" || Prop.IsValid() && !Prop.IsDestroyed && Prop.Active && Prop.Network.Active && Prop.Scene == host.Scene
			&& host.Adapter.IsValid() && host.Adapter.ScriptOwner( Prop ) == Owner && (Prop.Flags & GameObjectFlags.Hidden) == (GameObjectFlags)0;
	}

	public void Deliver( SBHub hub, List<Connection> audience )
	{
		var perm = Script.Program.Gui.Surfaces[Spec.Surface].Perm;
		string packet = null;
		var scanned = 0;
		foreach ( var player in audience )
		{
			if ( ++scanned > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			var actor = SuperuserHostState.PlayerId( player );
			var visible = actor is not null && (perm == "" || Script.State.Has( actor, perm ));
			if ( !visible )
			{
				if ( Recipients.Remove( player.Id ) ) SBMenuService.Send( hub, player, Script.Program.Id, "-" + Spec.Id, null );
				continue;
			}
			if ( !Recipients.Add( player.Id ) ) continue;
			packet ??= Spec.Packet( Until - RealTime.NowDouble );
			SBMenuService.Send( hub, player, Script.Program.Id, packet, Prop );
		}
	}
}
