public sealed class SBFollowOptions
{
	public const int Maximum = 64;
	public string Point = "head";
	public float X, Y, Z, Near, FadeIn, Scale, Margin;
	public float Far = 300f, FadeOut = 75f, Seconds = 1f / 6f;
	public float Minimum = 0.1f, MaximumScale = 4f;
	public bool Walls, Aim, Self, First, Spectating, Fixed, Offscreen;
	public int Limit = Maximum;

	static float Number( Dictionary<string, SBValue> named, string key, float low, float high, float fallback )
	{
		if ( named is null || !named.ContainsKey( key ) ) return fallback;
		return Math.Clamp( (float)SuperuserArgumentParser.ReadNumber( named[key].Text ), low, high );
	}

	static bool Flag( Dictionary<string, SBValue> named, string key ) => named is not null && named.ContainsKey( key ) && named[key].Text == "true";

	public static SBFollowOptions Read( List<SBValue> args, Dictionary<string, SBValue> named )
	{
		var result = new SBFollowOptions();
		var point = args[0].Text.ToLowerInvariant();
		if ( SBGuiSurface.In( point, "head chest feet left right origin" ) ) result.Point = point;
		result.X = Number( named, "x", -512f, 512f, 0f );
		result.Y = Number( named, "y", -512f, 512f, 0f );
		result.Z = Number( named, "z", -512f, 512f, 0f );
		result.Margin = Number( named, "margin", 0f, 2048f, 0f );
		result.Far = Number( named, "far", 0f, 8192f, result.Far );
		result.Near = Number( named, "near", 0f, result.Far, 0f );
		result.FadeIn = Number( named, "fadeIn", 0f, 8192f, 0f );
		result.FadeOut = Number( named, "fadeOut", 0f, 8192f, result.Far * 0.25f );
		result.Seconds = Number( named, "seconds", 0f, 5f, result.Seconds );
		result.Scale = Number( named, "scale", 0f, 8192f, 0f );
		result.Minimum = Number( named, "minimum", 0.1f, 4f, result.Minimum );
		result.MaximumScale = Number( named, "maximum", result.Minimum, 4f, result.MaximumScale );
		result.Limit = (int)Number( named, "limit", 1f, Maximum, Maximum );
		result.Walls = Flag( named, "walls" );
		result.Aim = Flag( named, "aim" );
		result.Self = Flag( named, "self" );
		result.First = Flag( named, "first" );
		result.Spectating = Flag( named, "spectating" );
		result.Fixed = Flag( named, "fixed" );
		result.Offscreen = Flag( named, "offscreen" );
		return result;
	}

	public bool Allows( bool self, bool first, bool spectating, bool aimed ) => (!self || Self && (!first || First))
		&& (!spectating || Spectating) && (!Aim || aimed);

	public void Offset( float leftX, float leftY, float size, out float x, out float y )
	{
		var side = Y;
		if ( Point == "left" ) side += 16f * size;
		else if ( Point == "right" ) side -= 16f * size;
		x = X * leftY + side * leftX;
		y = side * leftY - X * leftX;
	}

	public static string Subject( string steamId, Guid connection ) => steamId ?? "connection:" + connection.ToString();

	public float Opacity( float distance )
	{
		if ( !float.IsFinite( distance ) || distance < Near || distance > Far ) return 0f;
		var entering = FadeIn > 0f ? (distance - Near) / FadeIn : 1f;
		var leaving = FadeOut > 0f ? (Far - distance) / FadeOut : 1f;
		return MathF.Min( 1f, MathF.Min( entering, leaving ) );
	}

	public float Advance( float alpha, float target, float delta )
	{
		if ( Seconds == 0f ) return target;
		var step = delta / Seconds;
		return alpha < target ? MathF.Min( target, alpha + step ) : MathF.Max( target, alpha - step );
	}

	public float Scaling( float distance ) => Scale <= 0f ? 1f : distance <= 0f ? MaximumScale : Math.Clamp( Scale / distance, Minimum, MaximumScale );
}
