/// <summary>Breen exposes the property signature, not reflection or arbitrary CLR type handles. Intersect it with
/// the component's saved configuration. Nothing merely present on a live instance becomes a writable address.</summary>
public sealed class SBWeaponDiscovery
{
	static readonly string[] Omit = "admin,permission,owner,network,server,client,proxy,rpc,auth,developer,cheat,debug,enabled,flags,active,spawn,prefab,package,script,code,command,event,callback,signal,action,input,bind,control,physicsbody,transform,collision,team,playerid,inventory,cosmetic,hud,sound,muzzle,model,renderer,mesh,texture,skin,material,color,colour,tint,icon,crosshair,view,punch,shake,camera,animation,animgraph,particle,light,tracer,vfx,sfx,effect,offset,ragdoll,visibility,visible,hide,hidden,pose,handed,display,world,style,attachment,bone,skin,trail,flash,emissive,glow,preview,sprite,overlay,opacity,screen,visual,reticle,particle,sticker,decoration,interpolation,callback,scaleofmesh".Split( ',' );
	static readonly string[] Mechanics = "damage,headshot,limb,critical,crit,hit,force,impulse,knockback,bullet,pellet,projectile,penetrat,pierce,range,falloff,radius,blast,explosion,gravity,velocity,speed,accel,drag,bounce,ricochet,shots,shotcount,spread,cone,bloom,accuracy,precision,aim,ads,scope,zoom,fov,recoil,kick,climb,recovery,decay,stability,sway,move,walk,run,sprint,jump,crouch,airborne,ground,weight,slot,priority,ammo,reserve,round,shell,magazine,clip,reload,capacity,chamber,deploy,drawtime,holster,equip,delay,cooldown,rate,rof,rpm,automatic,burst,semi,trigger,firing,fire,attack,melee,stab,slash,swing,throw,reach,charge,heat,overheat,cooldown,cooling,energy,battery,fuel,fuse,lifetime,duration,stun,slow,poison,burn,bleed,power,drain,regen,heal,cost,stamina,shield,armor,armour,primary,secondary,tertiary,ballistic,balance,stat,handling,modifier,knockdown,detonate,windup,winddown,pump,cycle,rechamber,bolt,spinup,lockon,homing,tracking,ricochet,falloff,sensitivity".Split( ',' );
	static readonly string[] Containers = "config,settings,tuning,parameters,params,properties,options,data,profile".Split( ',' );
	static readonly string[] Nested = "min,max,minimum,maximum,multiplier,scale,bonus,penalty,factor,pitch,yaw,vertical,horizontal,x,y,start,end,base,amount,amountmin,amountmax,mode,type,power,amount,count,interval,time,step,threshold,limit,cap,persecond,perhit,pershot,value,ratio,distance,length,chance,probability,perburst,full,empty,normal,fast,slow,default,walking,moving,standing,air,hip,zoomed,aimed,rest,variance".Split( ',' );
	static readonly string[] Handled = "Ballistics,Npc,PrimaryAutomatic,SecondaryAutomatic,PrimaryDelay,SecondaryDelay,UsesAmmo,UsesClips,ClipMaxSize,StartingAmmo,SecondaryDefaultClip,SecondaryClipSize,ReloadTime,ReloadStartTime,FirstShellReloadTime,AutoReload,IncrementalReloading,CanCancelReload,ReloadCancelWindow,RecoilPitch,RecoilYaw,AttackDamageTags,UsableByNpcs,IsDropped".Split( ',' );
	Dictionary<string, Dictionary<string, object>> _enums = new Dictionary<string, Dictionary<string, object>>();
	Dictionary<SBWeaponSchema, List<SBWeaponField>> _pending = new Dictionary<SBWeaponSchema, List<SBWeaponField>>();
	public Dictionary<string, object> Ammo = new Dictionary<string, object>();

	public static bool Contains( string text, string[] terms )
	{
		foreach ( var term in terms ) if ( text.Contains( term ) ) return true;
		return false;
	}

	public void Inspect( SBWeaponSchema schema, BaseCombatWeapon gun, JsonObject data )
	{
		foreach ( var field in schema.Ammo ) Ammo[field.Info.Default] = field.Original;
		if ( data is not null ) Visit( schema, gun, data, "", false, 0 );
	}

	public void Finish( SBWeaponSchema schema )
	{
		foreach ( var field in schema.Ammo )
		{
			field.Options = Ammo;
			if ( field.Info.Choices.Count == Math.Min( Ammo.Count, 512 ) ) continue;
			field.Info.Choices = Ammo.Keys.Take( 512 ).ToList();
			if ( !field.Info.Choices.Contains( field.Info.Default ) ) field.Info.Choices[0] = field.Info.Default;
		}
		if ( !_pending.ContainsKey( schema ) ) return;
		foreach ( var field in _pending[schema] )
		{
			if ( field.Options.Count < 2 )
			{
				schema.Item.Fields.Remove( field.Info );
				schema.Fields.Remove( field.Info.Id );
				continue;
			}
			if ( !schema.Fields.ContainsKey( field.Info.Id ) )
			{
				schema.Fields[field.Info.Id] = field;
				schema.Item.Fields.Add( field.Info );
			}
			if ( field.Info.Choices.Count != field.Options.Count ) field.Info.Choices = field.Options.Keys.ToList();
		}
	}

	void Visit( SBWeaponSchema schema, object target, JsonObject data, string prefix, bool mechanical, int depth )
	{
		foreach ( var property in TypeLibrary.GetPropertyDescriptions( target, false ) )
		{
			var signature = property.ToString();
			var space = signature.LastIndexOf( ' ' );
			if ( space <= 0 ) continue;
			var name = signature.Substring( space + 1 );
			if ( name.Length == 0 || name.Length > 80 || name.Contains( '.' ) || name.StartsWith( "_" ) || data[name] is null ) continue;
			if ( depth == 0 && (schema.Native.Contains( name ) || Handled.Contains( name )) ) continue;
			var key = name.ToLowerInvariant();
			if ( Contains( key, Omit ) ) continue;
			var path = prefix + name;
			if ( path.Length > 175 ) continue;
			var match = Contains( key, Mechanics ) || mechanical && Nested.Contains( key );
			if ( data[name] is JsonObject child )
			{
				if ( depth >= 4 || !match && !Contains( key, Containers ) || child["_type"] is not null || child["Path"] is not null || child["__type"] is not null ) continue;
				var value = TypeLibrary.GetPropertyValue( target, name );
				if ( value is null || value is Component || value is GameObject || value is Resource ) continue;
				Visit( schema, value, child, path + ".", match, depth + 1 );
				continue;
			}
			if ( !match || data[name] is not JsonValue ) continue;
			var scalar = TypeLibrary.GetPropertyValue( target, name );
			var id = "custom." + path.ToLowerInvariant();
			if ( scalar is System.Enum member )
			{
				// No Type or Enum.GetValues(Type) in scripts: choices come only from actual authored enum values.
				var type = signature.Substring( 0, space );
				if ( !_enums.ContainsKey( type ) ) _enums.Add( type, new Dictionary<string, object>() );
				var choices = _enums[type];
				var text = member.ToString();
				if ( text.Length > 192 || text.Contains( ',' ) || choices.Count >= 512 ) continue;
				choices[text] = scalar;
				var field = schema.Add( id, "custom", path, path, scalar, 0, 0 );
				if ( field is null ) continue;
				field.Custom = true;
				field.Options = choices;
				if ( !_pending.ContainsKey( schema ) ) _pending[schema] = new List<SBWeaponField>();
				_pending[schema].Add( field );
				continue;
			}
			if ( scalar is Vector2 pair && (key.Contains( "recoil" ) || key.Contains( "spread" ) || key.Contains( "bloom" ) || key.Contains( "kick" )) )
			{
				var x = schema.Add( id + ".x", "custom", path + ".x", path, pair.x, -90, 90, 0 );
				var y = schema.Add( id + ".y", "custom", path + ".y", path, pair.y, -90, 90, 1 );
				if ( x is not null ) x.Custom = true;
				if ( y is not null ) y.Custom = true;
				continue;
			}
			if ( scalar is not int && scalar is not float && scalar is not double && scalar is not bool ) continue;
			if ( scalar is not bool && !SuperuserArgumentParser.IsNumber( SBWeaponField.Text( scalar ) ) ) continue;
			var number = scalar is bool ? 0.0 : SuperuserArgumentParser.ReadNumber( SBWeaponField.Text( scalar ) );
			var min = number < 0 || key.Contains( "recoil" ) || key.Contains( "pitch" ) || key.Contains( "yaw" ) ? -1000.0 : 0.0;
			var max = 10000.0;
			if ( key.Contains( "count" ) || key.Contains( "pellet" ) || key.Contains( "bullets" ) || key.Contains( "burst" ) ) max = 64.0;
			else if ( key.Contains( "range" ) || key.Contains( "force" ) || key.Contains( "velocity" ) ) max = 100000.0;
			else if ( key.Contains( "multiplier" ) || key.Contains( "scale" ) || key.Contains( "factor" ) ) max = 100.0;
			if ( number > 0 && (key.Contains( "delay" ) || key.Contains( "interval" ) || key.Contains( "time" ) || key.Contains( "rate" ) || key.Contains( "rpm" ) || key.Contains( "speed" ) || key.Contains( "cooldown" ) || key.Contains( "count" ) || key.Contains( "size" ) || key.Contains( "capacity" )) ) min = scalar is int ? 1.0 : Math.Min( 0.02, number );
			var added = schema.Add( id, "custom", path, path, scalar, Math.Min( min, number ), Math.Max( max, number ) );
			if ( added is not null ) added.Custom = true;
		}
	}
}
