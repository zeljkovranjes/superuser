/// <summary>A module found in the loaded scripts, as its type describes itself, and where it stands.</summary>
public sealed class SuperuserModuleEntry
{
	public const int MaximumTextLength = 256;

	/// <summary>The script type's name (for TypeLibrary), unique.</summary>
	public string TypeName { get; private set; }

	public string Id { get; private set; }
	public string Title { get; private set; }
	public string Version { get; private set; }
	public string Author { get; private set; }
	public int ApiVersion { get; private set; }

	/// <summary>Ids of the modules it needs, started before it.</summary>
	public List<string> Requires { get; private set; }

	/// <summary>running, stopped, disabled, skipped or failed.</summary>
	public string State { get; private set; }

	/// <summary>Why it isn't running, in plain words; "" when it is.</summary>
	public string Reason { get; private set; }

	/// <summary>Whether it is a class from another Workshop addon rather than an sBreen module.</summary>
	public bool External { get; private set; }

	/// <summary>An external addon's Workshop ID, read from where the engine mounted its file; "" when that can't be told.</summary>
	public string Package { get; private set; } = "";

	/// <summary>The permissions an external addon declares, as <see cref="SuperuserAddonRules.Declared"/> writes them.</summary>
	public string Declared { get; private set; } = "";

	/// <summary>What the owner should know before turning it on (its package or permissions changed); "" for nothing.</summary>
	public string Notice { get; set; } = "";

	public SuperuserAddonHealth Health { get; private set; }

	/// <summary>The events an external addon can stop things in (<see cref="SuperuserAddonSource.Protects"/>). All of them until its script was read.</summary>
	public List<string> Protects = SuperuserAddonSource.Protections.Split( ',' ).ToList();

	/// <summary>Whether it would have a say in this: OnDamage, OnChat, OnPhysgunGrab, OnCarry, or the name of a player's event.</summary>
	public bool Protecting( string what )
	{
		if ( what == "OnDamage" ) return Protects.Contains( what ) || Protects.Contains( "OnDamageEvent" );
		if ( SuperuserAddonSource.Protections.Contains( what ) ) return Protects.Contains( what );
		return Protects.Contains( "OnPlayerEvent" ) || what == "prop_spawn" && Protects.Contains( "OnSpawn" ) || what == "tool" && Protects.Contains( "OnTool" );
	}

	public string Description { get; private set; } = "";

	/// <summary>Makes this an external addon's entry: never one an sBreen module's rules apply to.</summary>
	public SuperuserModuleEntry FromAddon( string package, string declared, string description )
	{
		External = true;
		Description = Clip( description );
		Package = package ?? "";
		Declared = declared ?? "";
		Renew();
		return this;
	}

	/// <summary>An owner turned the external addon on again: what it did before no longer counts.</summary>
	public void Renew() => Health = new SuperuserAddonHealth();

	/// <summary>An addon refused before it could have an ID of its own: it is listed under its class name.</summary>
	public SuperuserModuleEntry Refuse( string reason )
	{
		Id = "";
		Mark( "skipped", reason );
		return this;
	}

	public SuperuserModuleEntry( string typeName, string id, string title, string version, string author, int apiVersion, string requires )
	{
		TypeName = typeName ?? "";
		Id = id ?? "";
		Title = Clip( title );
		Version = Clip( version );
		Author = Clip( author );
		ApiVersion = apiVersion;
		Requires = new List<string>();
		foreach ( var part in (requires ?? "").Split( ',' ) )
		{
			var trimmed = part.Trim();
			if ( trimmed != "" && !Requires.Contains( trimmed ) ) Requires.Add( trimmed );
		}

		State = "stopped";
		Reason = "";
	}

	public void Mark( string state, string reason )
	{
		State = state;
		Reason = reason ?? "";
	}

	public bool IsRunning => State == "running";

	static string Clip( string text )
	{
		var value = text ?? "";
		return value.Length > MaximumTextLength ? value.Substring( 0, MaximumTextLength ) : value;
	}
}
