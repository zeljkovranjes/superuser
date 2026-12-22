/// <summary>Context for a server-only metadata producer. Only Metadata is writable.</summary>
public sealed class SBDesignTransition
{
	public SBDesignMetadata Metadata { get; private set; }
	public SBDesign Before { get; private set; }
	public SBDesign Published { get; private set; }

	public SBDesignTransition( SBDesignMetadata metadata, SBDesign before, SBDesign published )
	{
		Metadata = metadata;
		Before = before;
		Published = published;
	}
}
