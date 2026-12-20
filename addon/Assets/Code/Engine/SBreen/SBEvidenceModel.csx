/// <summary>Immutable local model metadata. Only game resources and public package names are serialized.</summary>
public sealed class SBEvidenceModel
{
	public int Id;
	public string Path;
	public string Source;
	public BBox Bounds;
	public string Hold = "";
	public string Fallback = "";
	public bool Relative;

	public SBEvidenceModel( int id, Model model, BBox bounds, string mount )
	{
		Id = id;
		Bounds = bounds;
		var resource = model is null ? "" : model.ResourcePath ?? "";
		var mounted = resource.StartsWith( "mount://" );
		Path = mounted ? SBSpaceValues.Asset( resource.Substring( 8 ) ) : SBSpaceValues.Asset( resource );
		if ( mounted && Path != "" ) Path = Path.Length <= 248 ? "mount://" + Path : "";
		Source = SBDataValue.Label( mount ).Text;
		if ( Source != "" || mounted || Path == "" ) return;
		var package = Cloud.ResolvePrimaryAsset( Path );
		if ( package is null ) return;
		var label = (package.WorkshopId == 0 ? "" : "Workshop " + package.WorkshopId + " / ") + package.FullIdent;
		if ( SuperuserReplayProps.Label( label, SuperuserReplayProps.MaxSource ) ) Source = label;
	}

	public static void Vector( JsonArray row, Vector3 point )
	{
		row.Add( JsonValue.Create( point.x ) );
		row.Add( JsonValue.Create( point.y ) );
		row.Add( JsonValue.Create( point.z ) );
	}

	public static void Fixed( JsonArray row, Vector3 point, float scale )
	{
		row.Add( JsonValue.Create( (int)MathF.Round( point.x * scale ) ) );
		row.Add( JsonValue.Create( (int)MathF.Round( point.y * scale ) ) );
		row.Add( JsonValue.Create( (int)MathF.Round( point.z * scale ) ) );
	}

	public static void AnglesOf( JsonArray row, Angles angles )
	{
		row.Add( JsonValue.Create( angles.pitch ) );
		row.Add( JsonValue.Create( angles.yaw ) );
		row.Add( JsonValue.Create( angles.roll ) );
	}

	public void Gun( JsonArray guns )
	{
		var row = new JsonArray();
		row.Add( JsonValue.Create( Path ) );
		row.Add( JsonValue.Create( Source ) );
		row.Add( JsonValue.Create( Hold ) );
		row.Add( JsonValue.Create( Fallback ) );
		row.Add( JsonValue.Create( Relative ) );
		Vector( row, Bounds.Mins );
		Vector( row, Bounds.Maxs );
		guns.Add( row );
	}

	public void Prop( JsonArray row, Transform pose, Vector3 contact, bool first )
	{
		Fixed( row, pose.Position, 16f );
		var r = pose.Rotation;
		row.Add( JsonValue.Create( (int)MathF.Round( r.x * 32767f ) ) );
		row.Add( JsonValue.Create( (int)MathF.Round( r.y * 32767f ) ) );
		row.Add( JsonValue.Create( (int)MathF.Round( r.z * 32767f ) ) );
		row.Add( JsonValue.Create( (int)MathF.Round( r.w * 32767f ) ) );
		Fixed( row, pose.Scale, 1024f );
		Fixed( row, contact, 16f );
		if ( !first ) return;
		Fixed( row, Bounds.Mins, 16f );
		Fixed( row, Bounds.Maxs, 16f );
		row.Add( JsonValue.Create( Path ) );
		row.Add( JsonValue.Create( Source ) );
	}
}
