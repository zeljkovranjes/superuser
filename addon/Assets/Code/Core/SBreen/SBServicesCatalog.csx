public static class SBServicesCatalog
{
	public static void Load()
	{
		SBCatalog.Add( "timers.pause", "key:string", "int", "any", "Suspend all running timers with this key. Returns how many were paused." );
		SBCatalog.Add( "timers.resume", "key:string", "int", "any", "Resume paused timers with their remaining delay, without firing missed intervals." );
		SBCatalog.Add( "timers.remaining", "key:string", "number", "any", "Seconds until the next timer with this key, including paused delays. Missing returns -1." );
		SBCatalog.Add( "timers.paused", "key:string", "int", "any", "Count paused timers for a key." );
		SBCatalog.Add( "timers.debounce", "seconds:number key:string", "bool", "any", "Replace pending timers for this key with one trailing callback. False when full or throttled." );
		SBCatalog.Add( "timers.throttle", "seconds:number key:string", "bool", "any", "Schedule only if the key is idle. Returns true for the first accepted request." );
		SBCatalog.Add( "timers.repeat", "seconds:number key:string count:int", "bool", "any", "Run 1 to 3600 times, at intervals of 0.25 to 86400 seconds. No catch-up or caller authority." );
		SBCatalog.Add( "timers.clear", "", "int", "any", "Cancel all timers belonging to this module. Return the number removed." );
		SBCatalog.Add( "timers.count", "", "int", "any", "Total occupied timer slots, including paused ones, out of 16." );
		SBCatalog.Add( "pages.begin", "title:string delay:int", "void", "page", "Start a reader for yourself or the joining player. Delay Accept by 0 to 5 seconds. Close stays available." );
		SBCatalog.Add( "pages.tab", "label:string", "void", "page", "Start one of up to five tabs. Add one document per tab. Optional for a single page." );
		SBCatalog.Add( "ui.web_view", "url:string fallback?:string format?:string", "void", "page", "Add a public HTTPS page from a literal or local setting. Opens as a real web page. The local fallback shows if it can't load. Fallback format: markdown (default) or html." );
		SBCatalog.Add( "ui.html_view", "content:string format?:string", "void", "page", "Add native content. Format: html (default) or markdown. Local HTML supports simple text styles in a style tag. No scripts, forms or automatic subresources." );
		SBCatalog.Add( "pages.website", "url:string", "void", "page", "Give the page you just added a button that opens this trusted website in the player's browser. Literal or local setting. Empty: no button." );
		SBCatalog.Add( "pages.show", "", "bool", "page", "Present this handler's completed reader. Returns false on rate limit or if the target left." );
		SBCatalog.Add( "pages.trusted", "url:string", "bool", "any", "Check the owner's exact HTTPS domain list without making a network request." );
		SBCatalog.Add( "http.get", "url:string key:string", "bool", "http", "At startup or by command, request a public document from a trusted literal HTTPS URL. No query, cookies, redirects or headers. False if unavailable or throttled." );
		SBCatalog.Add( "http.head", "url:string key:string", "bool", "http", "Check a trusted static URL without a response body. Same limits as http.get." );
		SBCatalog.Event( "http.response", "key:string status:int format:string content:string", "A private, unauthenticated callback for this module. Status zero means failure. Up to 4096 characters of html, markdown, json or text." );
	}
}
