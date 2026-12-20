/// <summary>Expose Sandbox's declared permissions to the rank editor. Only the dedicated server operator's
/// companion can change config/users.json. Neither a client nor the Workshop addon can write that file.</summary>
public sealed class SuperuserNativeModule : SuperuserModule
{
	public override string Id() => "native";
	public override string Title() => "Sandbox permissions";
	public override string Description() => "Grant Sandbox and addon permissions under Ranks → Permissions. Native checks need the optional services/permissions helper and a server operator allowlist. Never grants network host status.";
	public override string Author() => "chomnr";

	GameObject _object;

	public override void Start()
	{
		var names = new List<string>();
		foreach ( var entry in Permissions.All )
		{
			if ( names.Count >= SuperuserNativeGrants.Maximum ) break;
			var name = entry.Name;
			if ( !SuperuserNativeGrants.Valid( name ) || names.Contains( name ) ) continue;
			var title = name == "admin" ? "Full Sandbox admin" : name;
			var help = name == "admin" ? "All native admin actions, including kick, ban, cleanup and settings. This does not grant Superuser ownership."
				: "Ask the operator's permission helper for " + name + ". Existing native grants are never removed.";
			Superuser.Permission( "native." + name, title, help, "", "Sandbox and addons" );
			names.Add( name );
		}
		if ( !Networking.IsDedicatedServer ) return;
		_object = Game.ActiveScene.CreateObject( true );
		_object.Name = "Superuser Sandbox permissions";
		_object.Flags = _object.Flags | GameObjectFlags.NotSaved;
		Superuser.Own( _object );
		_object.Components.Create<SuperuserNativePublisher>().Names = names;
	}

	public override void Stop()
	{
		if ( _object is not null && _object.IsValid() ) _object.Destroy();
		_object = null;
	}
}
