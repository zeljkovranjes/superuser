/// <summary>Local playback metadata, never a request to install a mount or run a weapon prefab.</summary>
public sealed class SuperuserReplayWeapon
{
	public bool Visible { get; private set; }
	public string ModelPath { get; private set; } = "";
	public string Source { get; private set; } = "";
	public string HoldType { get; private set; } = "";
	public string FallbackHoldType { get; private set; } = "";
	public bool HandRelative { get; private set; }
	public Vector3 Position { get; set; }
	public Rotation Rotation { get; set; }
	public Vector3 Scale { get; set; }
	public Vector3 Mins { get; private set; }
	public Vector3 Maxs { get; private set; }
	SuperuserReplayWeapon[] _frames;
	Transform[] _poses;

	static Vector3 Vector( JsonArray row, int i )
	{
		var v = new Vector3( row[i].GetValue<float>(), row[i + 1].GetValue<float>(), row[i + 2].GetValue<float>() );
		if ( !(v.x >= -100000000f && v.x <= 100000000f && v.y >= -100000000f && v.y <= 100000000f && v.z >= -100000000f && v.z <= 100000000f) )
			throw new Exception( "Invalid weapon coordinates." );
		return v;
	}

	public bool Read( JsonObject clip, int count )
	{
		if ( !clip.ContainsKey( "guns" ) ) return !clip.ContainsKey( "poses" );
		var guns = SuperuserJson.Array( clip, "guns", count, "Replay" );
		var samples = SuperuserJson.Array( clip, "poses", count, "Replay" );
		var models = new SuperuserReplayWeapon[guns.Count];
		_frames = new SuperuserReplayWeapon[count];
		_poses = new Transform[count];
		for ( int i = 0; i < guns.Count; i++ )
		{
			if ( guns[i] is not JsonArray row || row.Count != 11 ) return false;
			var model = new SuperuserReplayWeapon();
			model.ModelPath = row[0].GetValue<string>();
			model.Source = row[1].GetValue<string>();
			model.HoldType = row[2].GetValue<string>();
			model.FallbackHoldType = row[3].GetValue<string>();
			model.HandRelative = row[4].GetValue<bool>();
			model.Mins = Vector( row, 5 );
			model.Maxs = Vector( row, 8 );
			if ( model.ModelPath.Length > 256 || model.Source.Length > 256 || model.HoldType.Length > 64 || model.FallbackHoldType.Length > 64
				|| model.Maxs.x < model.Mins.x || model.Maxs.y < model.Mins.y || model.Maxs.z < model.Mins.z ) return false;
			models[i] = model;
		}
		var last = -1;
		for ( int i = 0; i < samples.Count; i++ )
		{
			if ( samples[i] is not JsonArray row || row.Count != 11 ) return false;
			var frame = row[0].GetValue<int>();
			var id = row[1].GetValue<int>();
			if ( frame <= last || frame >= count || id < 0 || id >= models.Length ) return false;
			var a = Vector( row, 5 );
			_frames[frame] = models[id];
			_poses[frame] = new Transform( Vector( row, 2 ), new Angles( a.x, a.y, a.z ).ToRotation(), Vector( row, 8 ) );
			last = frame;
		}
		return true;
	}

	public void Seek( int index, float share )
	{
		var gun = _frames is null ? null : _frames[index];
		Visible = gun is not null;
		ModelPath = Visible ? gun.ModelPath : "";
		Source = Visible ? gun.Source : "";
		HoldType = Visible ? gun.HoldType : "";
		FallbackHoldType = Visible ? gun.FallbackHoldType : "";
		HandRelative = Visible && gun.HandRelative;
		if ( !Visible ) return;
		Mins = gun.Mins;
		Maxs = gun.Maxs;
		var a = _poses[index];
		Position = a.Position;
		Rotation = a.Rotation;
		Scale = a.Scale;
		if ( share <= 0f || index + 1 >= _frames.Length || _frames[index + 1] != gun ) return;
		var b = _poses[index + 1];
		Position += (b.Position - a.Position) * share;
		Rotation = SuperuserReplayClip.Blend( a.Rotation, b.Rotation, share );
		Scale += (b.Scale - a.Scale) * share;
	}
}
