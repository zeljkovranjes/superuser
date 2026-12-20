/// <summary>One catalog-issued binding. The engine path comes from the provider, never a script, map key or network string.</summary>
public sealed class SBWeaponField
{
	public SBStatField Info;
	public string[] Path;
	public int Axis = -1;
	public object Original;
	public Dictionary<string, object> Options;
	public bool Custom;

	public static string Text( object value )
	{
		if ( value is bool b ) return b ? "true" : "false";
		if ( value is int n ) return SuperuserArgumentParser.Whole( n );
		if ( value is BaseAmmoResource ammo ) return ammo.ResourcePath;
		if ( value is float f && !float.IsFinite( f ) || value is double d && !double.IsFinite( d ) ) return "";
		var text = value.ToString().Replace( ',', '.' );
		if ( !text.Contains( 'E' ) && !text.Contains( 'e' ) ) return text;
		if ( value is float small ) return SuperuserArgumentParser.Format( small );
		if ( value is double precise ) return SuperuserArgumentParser.Format( precise );
		return text;
	}

	public object Decode( string text )
	{
		if ( Options is not null ) return Options[text];
		if ( Info.Kind == "choice" ) return text;
		if ( Info.Kind == "bool" ) return text == "true";
		var n = SuperuserArgumentParser.ReadNumber( text );
		if ( Info.Kind == "integer" ) return (int)n;
		if ( Original is double ) return n;
		return (float)n;
	}

	public object Read( object target )
	{
		var value = target;
		foreach ( var name in Path )
		{
			value = TypeLibrary.GetPropertyValue( value, name );
			if ( value is null ) throw new Exception( "Cannot read " + Info.Id + "." );
		}
		if ( Axis < 0 ) return value;
		var v = (Vector2)value;
		return Axis == 0 ? v.x : v.y;
	}

	// A config may be a struct, including Ballistics and Npc. Write boxed parents back outwards.
	// Never traverse a live link into a prefab, an engine resource, or another component.
	void Set( object target, object template, int index, object value )
	{
		var name = Path[index];
		if ( index + 1 < Path.Length )
		{
			var child = TypeLibrary.GetPropertyValue( target, name );
			var source = template is null ? null : TypeLibrary.GetPropertyValue( template, name );
			if ( child is null || child is Component || child is Resource || child is GameObject || Custom && child == source )
				throw new Exception( "Shared or missing configuration for " + Info.Id + "." );
			Set( child, source, index + 1, value );
			value = child;
		}
		else if ( Axis >= 0 )
		{
			var old = (Vector2)TypeLibrary.GetPropertyValue( target, name );
			value = Axis == 0 ? new Vector2( (float)value, old.y ) : new Vector2( old.x, (float)value );
		}
		if ( !TypeLibrary.SetProperty( target, name, value ) ) throw new Exception( "The game refused " + Info.Id + "." );
	}

	public void Write( BaseCombatWeapon target, BaseCombatWeapon template, object value )
	{
		if ( target == template || target.GameObject is PrefabScene || target.Scene is PrefabScene ) throw new Exception( "Cannot change a weapon template." );
		Set( target, template, 0, value );
		if ( !Read( target ).Equals( value ) ) throw new Exception( "The game did not accept " + Info.Id + "." );
	}
}
