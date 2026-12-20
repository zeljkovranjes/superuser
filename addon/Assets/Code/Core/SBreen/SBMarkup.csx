/// <summary>Engine-free bounded HTML/CSS subset shared by compiler, host, preview and receiving client.</summary>
public sealed class SBMarkup
{
	public const int MaxHtml = 4096;
	public const int MaxCss = 4096;
	public SBMarkupNode Root;
	public SBMarkupNode Row;
	public string Error = "";
	public string ErrorSource = "";
	public int ErrorOffset = -1;

	public static SBMarkup Parse( string html, string css, SBMarkupSchema schema )
	{
		var reader = new SBMarkupReader( schema );
		try
		{
			return reader.Read( html ?? "", css ?? "" );
		}
		catch ( Exception e )
		{
			if ( reader.ErrorOffset < 0 ) throw new Exception( e.Message );
			// Never return a partially parsed tree after a failed declaration.
			return new SBMarkup { Error = e.Message, ErrorOffset = reader.ErrorOffset, ErrorSource = reader.Source };
		}
	}
}
