/// <summary>Pure calculations on supplied times. Offsets are fixed minutes east of UTC, never host-local time.</summary>
public static class SBCalendarCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 5, "date.unix", "year:int month:int day:int hour?:int minute?:int second?:int offset_minutes?:int", "int", "Build Unix seconds from a valid date (years 1-9999). Defaults to midnight UTC. Fixed offsets range from -840 to 840 minutes; UTC and local years must fit." );
		SBCatalog.Pure( 5, "date.iso", "unix:int offset_minutes?:int", "string", "Format Unix seconds as YYYY-MM-DDTHH:MM:SSZ or with a fixed signed HH:MM offset instead of Z." );
		SBCatalog.Pure( 5, "date.valid_iso", "text:string", "bool", "Test a YYYY-MM-DD UTC date or YYYY-MM-DDTHH:MM:SS with Z or signed HH:MM (up to 14 hours). No leap seconds; local and UTC years 1-9999." );
		SBCatalog.Pure( 5, "date.parse_iso", "text:string", "int", "Read Unix seconds from an ISO date (midnight UTC) or zoned whole-second timestamp. Check date.valid_iso first; invalid input stops the handler." );
		SBCatalog.Pure( 5, "date.offset", "minutes:int", "string", "Format a fixed UTC offset in minutes (-840 to 840) as signed HH:MM, including +00:00." );
		SBCatalog.Pure( 5, "date.parse_offset", "text:string", "int", "Read Z or a signed HH:MM offset as minutes east of UTC. Invalid offsets or magnitudes above 14 hours stop the handler." );
		SBCatalog.Pure( 5, "date.ymd", "unix:int offset_minutes?:int", "string", "Format Unix seconds as a sortable YYYY-MM-DD day key, UTC unless offset." );
		SBCatalog.Pure( 5, "date.clock", "unix:int offset_minutes?:int", "string", "Format Unix seconds as a 24-hour HH:MM:SS clock, UTC unless offset." );
		SBCatalog.Pure( 5, "date.year", "unix:int offset_minutes?:int", "int", "Gregorian year (1-9999), UTC unless offset. May differ from the ISO week year." );
		SBCatalog.Pure( 5, "date.month", "unix:int offset_minutes?:int", "int", "Calendar month (January = 1), UTC unless offset." );
		SBCatalog.Pure( 5, "date.day", "unix:int offset_minutes?:int", "int", "Day of the month (1-31), UTC unless offset." );
		SBCatalog.Pure( 5, "date.hour", "unix:int offset_minutes?:int", "int", "Hour of the day (0-23), UTC unless offset." );
		SBCatalog.Pure( 5, "date.minute", "unix:int offset_minutes?:int", "int", "Minute within the hour (0-59), UTC unless offset." );
		SBCatalog.Pure( 5, "date.second", "unix:int offset_minutes?:int", "int", "Second within the minute (0-59), UTC unless offset." );
		SBCatalog.Pure( 5, "date.second_of_day", "unix:int offset_minutes?:int", "int", "Seconds since midnight (0-86399), UTC unless offset. Use for recurring schedules." );
		SBCatalog.Pure( 5, "date.weekday", "unix:int offset_minutes?:int", "int", "ISO weekday, Monday = 1 through Sunday = 7, UTC unless offset." );
		SBCatalog.Pure( 5, "date.day_of_year", "unix:int offset_minutes?:int", "int", "Calendar day number (January 1 = 1), UTC unless offset." );
		SBCatalog.Pure( 5, "date.iso_week", "unix:int offset_minutes?:int", "int", "ISO week (1-53), UTC unless offset. Monday starts week one when it contains January 4." );
		SBCatalog.Pure( 5, "date.iso_year", "unix:int offset_minutes?:int", "int", "Year of the current ISO week's Thursday, UTC unless offset. Pair with date.iso_week for weekly keys." );
		SBCatalog.Pure( 5, "date.is_leap", "year:int", "bool", "Does this Gregorian year (1-9999) have February 29?" );
		SBCatalog.Pure( 5, "date.days_in_month", "year:int month:int", "int", "Last valid day of month 1-12 in year 1-9999, including leap days." );
		SBCatalog.Pure( 5, "date.start_of_day", "unix:int offset_minutes?:int", "int", "Unix seconds at midnight starting this day, UTC unless offset." );
		SBCatalog.Pure( 5, "date.start_of_week", "unix:int offset_minutes?:int", "int", "Unix seconds at Monday midnight starting this ISO week, UTC unless offset." );
		SBCatalog.Pure( 5, "date.start_of_month", "unix:int offset_minutes?:int", "int", "Unix seconds at midnight on the first day of this month, UTC unless offset." );
		SBCatalog.Pure( 5, "date.start_of_year", "unix:int offset_minutes?:int", "int", "Unix seconds at midnight on January 1 of this calendar year, UTC unless offset." );
		SBCatalog.Pure( 5, "date.at_time", "unix:int second_of_day:int offset_minutes?:int", "int", "Unix seconds on the same date at 0-86399 seconds after midnight, UTC unless offset. May be in the past." );
		SBCatalog.Pure( 5, "date.add_months", "unix:int months:int offset_minutes?:int", "int", "Shift by signed calendar months, keeping the clock and clipping to the last valid day. UTC unless offset." );
		SBCatalog.Pure( 5, "date.days_between", "from_unix:int to_unix:int offset_minutes?:int", "int", "Signed count of midnights crossed, UTC unless offset. Two times on the same day give zero." );

		SBCatalog.Pure( 5, "duration.clock", "seconds:int", "string", "Format a nonnegative length as HH:MM:SS. Total hours do not wrap at midnight." );
		SBCatalog.Pure( 5, "duration.parse_clock", "text:string", "int", "Parse M:SS or H:MM:SS into nonnegative seconds. First field allows 1-16 digits; invalid or excessive values give -1." );
		SBCatalog.Pure( 5, "duration.parse_compound", "text:string", "int", "Read positive lengths like 2d4h30m in decreasing w,d,h,m,s order. No spaces, zero terms, leading zeros or permanent values. Invalid or excessive lengths give -1." );
		SBCatalog.Pure( 5, "duration.countdown", "seconds:number", "string", "Round remaining seconds up to M:SS, clamping expired countdowns to 0:00. Minutes do not wrap." );
		SBCatalog.Pure( 5, "duration.stopwatch", "milliseconds:int", "string", "Format a nonnegative lap or race time as M:SS.mmm with total minutes." );
		SBCatalog.Pure( 5, "duration.progress", "started:number seconds:number now:number", "number", "Cooldown fraction elapsed from 0 before the start to 1 when ready. Supply a positive length and times from one clock." );

		SBCatalog.Pure( 5, "schedule.period_start", "now:int period:int anchor?:int", "int", "Latest boundary at or before now for a positive interval in seconds repeating both ways from anchor (default 0)." );
		SBCatalog.Pure( 5, "schedule.next_period", "now:int period:int anchor?:int", "int", "First boundary strictly after now for a positive interval in seconds repeating both ways from anchor (default 0)." );
		SBCatalog.Pure( 5, "schedule.crossings", "previous:int now:int period:int anchor?:int", "int", "Count interval boundaries in (previous, now], zero on clock rollback. Positive period in seconds, repeating both ways from anchor (default 0)." );
		SBCatalog.Pure( 5, "schedule.next_daily", "unix:int second_of_day:int offset_minutes?:int", "int", "Next Unix time strictly after input at 0-86399 seconds past midnight, UTC unless offset." );
		SBCatalog.Pure( 5, "schedule.next_weekly", "unix:int weekdays:string second_of_day:int offset_minutes?:int", "int", "Next Unix time strictly after input on selected weekdays (1-7 digits, e.g. 135 for Mon/Wed/Fri) at 0-86399 seconds past midnight, UTC unless offset." );
		SBCatalog.Pure( 5, "schedule.next_monthly", "unix:int day:int second_of_day:int offset_minutes?:int", "int", "Next Unix time strictly after input on day 1-31 at 0-86399 seconds past midnight. Clip to month end, UTC unless offset." );
		SBCatalog.Pure( 5, "schedule.in_hours", "unix:int start_second:int end_second:int offset_minutes?:int", "bool", "Daily window in seconds after midnight, UTC unless offset. Start inclusive (0-86399), end exclusive (0-86400); wraps overnight, equal endpoints are empty." );
	}
}
