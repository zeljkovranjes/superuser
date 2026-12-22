public static class SUPerfPolicy
{
	public static bool Threshold( string key, double value ) => key == "alerts" ? value == 0 || value == 1 :
		key == "spikeMs" ? value == 0 || value >= 1 && value <= 60000 :
		key == "scanSec" ? value >= 1 && value <= 60 :
		key == "cooldownSec" ? value >= 5 && value <= 3600 :
		key == "clusterSize" ? value >= 2 && value <= 128 && Math.Floor( value ) == value :
		key == "fastSpeed" ? value >= 1 && value <= 100000 : key == "warningPct" && value >= 0 && value <= 1000;

	// Keep distinct denials visible without letting arbitrary client input create throttle keys.
	public static string Refusal( string actor, string verb ) => actor + "|performance|" + (Permission( verb ) == "" ? "invalid" : verb);

	public static string Permission( string verb )
	{
		switch ( verb )
		{
			case "json": case "csv": return SuperuserPermissions.PerformanceExport;
			case "freezeAll": case "clearEffects": return SuperuserPermissions.PerformanceEmergency;
			case "pause": case "reload": case "resume": return SuperuserPermissions.ModulesManage;
			case "highlight": case "freeze": case "sleep": case "cleanup": case "ragdolls": case "travel": case "freezeCluster": case "removeCluster": case "removeModel": return SuperuserPermissions.PerformanceAct;
			case "custom": case "view": return SuperuserPermissions.PerformanceView;
		}
		return "";
	}
}
