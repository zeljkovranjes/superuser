/// <summary>One slot in a reused gameplay ring. No live objects are retained here.</summary>
public sealed class SBEvidenceFrame
{
	public double At;
	public Vector3 Position;
	public Angles View;
	public Vector3 Velocity;
	public string Weapon;
	public int Flags;
	public SBEvidenceModel Gun;
	public Transform GunPose;
	public SBEvidenceModel Prop;
	public Transform PropPose;
	public Vector3 Contact;
	public int Grip;

	public void Write( JsonArray frames, float time )
	{
		var row = new JsonArray();
		row.Add( JsonValue.Create( time ) );
		SBEvidenceModel.Vector( row, Position );
		SBEvidenceModel.AnglesOf( row, View );
		SBEvidenceModel.Vector( row, Velocity );
		row.Add( JsonValue.Create( Weapon ) );
		row.Add( JsonValue.Create( Flags ) );
		frames.Add( row );
	}

	public void WriteGun( JsonArray poses, int frame, int index )
	{
		var row = new JsonArray();
		row.Add( JsonValue.Create( frame ) );
		row.Add( JsonValue.Create( index ) );
		SBEvidenceModel.Vector( row, GunPose.Position );
		SBEvidenceModel.AnglesOf( row, GunPose.Rotation.Angles() );
		SBEvidenceModel.Vector( row, GunPose.Scale );
		poses.Add( row );
	}

	public void WriteProp( JsonArray props, float time, int index, bool first )
	{
		var row = new JsonArray();
		row.Add( JsonValue.Create( (int)MathF.Round( time * 1000f ) ) );
		row.Add( JsonValue.Create( index ) );
		row.Add( JsonValue.Create( Prop is null ? SuperuserReplayProps.Removed : Grip ) );
		if ( Prop is not null ) Prop.Prop( row, PropPose, Contact, first );
		props.Add( row );
	}
}
