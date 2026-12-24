/// <summary>0.1.26 had 24 types with plain names. Another addon with one of them, nested or not, would have stopped both.</summary>
public sealed class SuperuserCalNames
{
	EyeTrack _track = new EyeTrack();
	SBCalTrack _own = new SBCalTrack();

	public int Total() => _track.Count + _own.Count;

	sealed class EyeTrack // expect SU_TYPE_NAME
	{
		public int Count;
	}

	sealed class SBCalTrack
	{
		public int Count;
	}
}

public sealed class EmptyState // expect SU_TYPE_NAME
{
	public int Count;
}
