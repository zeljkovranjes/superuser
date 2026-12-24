/// <summary>0.1.27: the translations were filled by callbacks kept in a static dictionary. After the script reload at game start
/// every text of a non-English menu threw "The script closure is no longer current".</summary>
public static class SuCalPacks
{
	static readonly Dictionary<string, System.Action<List<string>>> Loaders = new Dictionary<string, System.Action<List<string>>>(); // expect SU_STATIC_CALLBACK
	static readonly List<string> Actions = new List<string>();

	public static int Count() => Loaders.Count + Actions.Count;
}

public sealed class SuCalButton
{
	System.Action _clicked;

	public void Click()
	{
		if ( _clicked is not null ) _clicked();
	}
}
