/// <summary>Proleptic Gregorian calendar on whole Unix seconds. All times come from the caller.</summary>
public static class SBCalendar
{
	const long Day = 86400;
	const long FirstUnix = -62135596800L;
	const long LastUnix = SuperuserUtc.MaximumSeconds;
	const long InvalidUnix = FirstUnix - 1;
	const long Limit = (long)SuperuserArgumentParser.MaximumMagnitude;

	public static SBValue Call( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "date.unix":
				var day = DayIndex( Read( args, 0 ), Read( args, 1 ), Read( args, 2 ) );
				if ( day < 0 ) throw new Exception( "Invalid calendar date." );
				var clock = Optional( args, 3, 0, 23 ) * 3600 + Optional( args, 4, 0, 59 ) * 60 + Optional( args, 5, 0, 59 );
				return Instant( day * Day + clock, Offset( args, 6 ) );
			case "date.valid_iso": return SBDataValue.Bool( ParseIso( args[0].Text ) != InvalidUnix );
			case "date.parse_iso": return SBDataValue.Int( Unix( ParseIso( args[0].Text ) ) );
			case "date.offset": return SBDataValue.Text( Zone( Read( args, 0, -840, 840 ) ) );
			case "date.parse_offset":
				var minutes = ParseZone( args[0].Text, 0 );
				if ( minutes > 840 ) throw new Exception( "Expected Z or an offset from -14:00 to +14:00." );
				return SBDataValue.Int( minutes );
			case "date.is_leap": return SBDataValue.Bool( Leap( Read( args, 0, 1, 9999 ) ) );
			case "date.days_in_month": return SBDataValue.Int( Days( Read( args, 0, 1, 9999 ), Read( args, 1, 1, 12 ) ) );
			case "date.days_between":
				var offset = Offset( args, 2 );
				return SBDataValue.Int( Local( Read( args, 1 ), offset ) / Day - Local( Read( args, 0 ), offset ) / Day );
			case "date.at_time":
			case "date.add_months":
			case "schedule.next_daily":
			case "schedule.next_weekly":
			case "schedule.next_monthly":
			case "schedule.in_hours": return CalendarWindow( name, args );
			case "schedule.period_start":
			case "schedule.next_period":
			case "schedule.crossings": return Period( name, args );
			case "duration.parse_clock": return SBDataValue.Int( ParseClock( args[0].Text ) );
			case "duration.parse_compound": return SBDataValue.Int( ParseCompound( args[0].Text ) );
			case "duration.clock": return SBDataValue.Text( Clock( Read( args, 0, 0 ) ) );
			case "duration.countdown": return SBDataValue.Text( Minutes( (long)Math.Ceiling( Math.Max( 0.0, Number( args[0] ) ) ) ) );
			case "duration.stopwatch":
				var ms = Read( args, 0, 0 );
				return SBDataValue.Text( Minutes( ms / 1000 ) + "." + Pad( ms % 1000, 3 ) );
			case "duration.progress":
				var length = Number( args[1] );
				if ( length <= 0 ) throw new Exception( "Expected a positive cooldown." );
				var elapsed = Number( args[2] ) - Number( args[0] );
				return SBDataValue.Number( elapsed <= 0 ? 0.0 : elapsed >= length ? 1.0 : elapsed / length );
		}
		return DatePart( name, Read( args, 0 ), Offset( args, 1 ) );
	}

	static long Read( List<SBValue> args, int index, long min = -Limit, long max = Limit )
	{
		var value = args[index];
		if ( value.Kind != "int" || value.Text.Length > 19 || !SuperuserArgumentParser.IsInteger( value.Text ) ) throw new Exception( "Expected an integer." );
		var n = SuperuserArgumentParser.ReadInteger( value.Text );
		if ( n < min || n > max ) throw new Exception( "Time argument out of range." );
		return n;
	}

	static long Optional( List<SBValue> args, int index, long min = -Limit, long max = Limit ) => index < args.Count ? Read( args, index, min, max ) : 0L;
	static long Offset( List<SBValue> args, int index ) => Optional( args, index, -840, 840 ) * 60;

	static double Number( SBValue value )
	{
		if ( !SBChecker.Number( value.Kind ) || !SuperuserArgumentParser.IsNumber( value.Text ) ) throw new Exception( "Expected seconds." );
		var n = SuperuserArgumentParser.ReadNumber( value.Text );
		if ( !double.IsFinite( n ) || Math.Abs( n ) > Limit ) throw new Exception( "Seconds out of range." );
		return n;
	}

	static long Unix( long seconds )
	{
		if ( seconds < FirstUnix || seconds > LastUnix ) throw new Exception( "Expected a valid timestamp in years 1-9999." );
		return seconds;
	}

	// Local seconds start at 0001-01-01 00:00:00 (Monday). Both representations must fit.
	static long Local( long unix, long offset ) => Unix( Unix( unix ) + offset ) - FirstUnix;
	static SBValue Instant( long local, long offset ) => SBDataValue.Int( Unix( Unix( local + FirstUnix ) - offset ) );

	static bool Leap( long year ) => year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);

	static long Days( long year, long month )
	{
		if ( month == 2 ) return Leap( year ) ? 29 : 28;
		return month == 4 || month == 6 || month == 9 || month == 11 ? 30 : 31;
	}

	static long January( long year )
	{
		var previous = year - 1;
		return previous * 365 + previous / 4 - previous / 100 + previous / 400;
	}

	static long DayIndex( long year, long month, long day )
	{
		if ( year < 1 || year > 9999 || month < 1 || month > 12 || day < 1 || day > Days( year, month ) ) return -1;
		var before = (367 * month - 362) / 12;
		if ( month > 2 ) before -= Leap( year ) ? 1 : 2;
		return January( year ) + before + day - 1;
	}

	// Count completed 400-, 100-, 4- and 1-year blocks. A final leap day belongs to
	// the last year of its block, not the first year of the following one.
	static long Year( long day )
	{
		var cycles = day / 146097;
		var rest = day % 146097;
		var centuries = Math.Min( 3L, rest / 36524 );
		rest -= centuries * 36524;
		return 1 + cycles * 400 + centuries * 100 + rest / 1461 * 4 + Math.Min( 3L, rest % 1461 / 365 );
	}

	static long Month( long year, long day )
	{
		var within = day - January( year );
		for ( var month = 1; month < 12; month++ )
		{
			var days = Days( year, month );
			if ( within < days ) return month;
			within -= days;
		}
		return 12;
	}

	static SBValue DatePart( string name, long unix, long offset )
	{
		var local = Local( unix, offset );
		var day = local / Day;
		var clock = local % Day;
		switch ( name )
		{
			case "date.clock": return SBDataValue.Text( Clock( clock ) );
			case "date.hour": return SBDataValue.Int( clock / 3600 );
			case "date.minute": return SBDataValue.Int( clock / 60 % 60 );
			case "date.second": return SBDataValue.Int( clock % 60 );
			case "date.second_of_day": return SBDataValue.Int( clock );
			case "date.weekday": return SBDataValue.Int( day % 7 + 1 );
			case "date.start_of_day": return Instant( day * Day, offset );
			case "date.start_of_week": return Instant( (day - day % 7) * Day, offset );
			case "date.iso_year":
			case "date.iso_week":
				var thursday = day - day % 7 + 3;
				var isoYear = Year( thursday );
				return SBDataValue.Int( name == "date.iso_year" ? isoYear : (thursday - January( isoYear )) / 7 + 1 );
		}
		var year = Year( day );
		if ( name == "date.year" ) return SBDataValue.Int( year );
		if ( name == "date.day_of_year" ) return SBDataValue.Int( day - January( year ) + 1 );
		if ( name == "date.start_of_year" ) return Instant( January( year ) * Day, offset );
		var month = Month( year, day );
		if ( name == "date.month" ) return SBDataValue.Int( month );
		var first = DayIndex( year, month, 1 );
		if ( name == "date.start_of_month" ) return Instant( first * Day, offset );
		if ( name == "date.day" ) return SBDataValue.Int( day - first + 1 );
		if ( name != "date.iso" && name != "date.ymd" ) throw new Exception( "Unknown calendar operation." );
		var ymd = Pad( year, 4 ) + "-" + Pad( month ) + "-" + Pad( day - first + 1 );
		return SBDataValue.Text( name == "date.ymd" ? ymd : ymd + "T" + Clock( clock ) + (offset == 0 ? "Z" : Zone( offset / 60 )) );
	}

	static string Pad( long n, int width = 2 ) => SuperuserArgumentParser.Whole( n ).PadLeft( width, '0' );
	static string Clock( long seconds ) => Pad( seconds / 3600 ) + ":" + Pad( seconds / 60 % 60 ) + ":" + Pad( seconds % 60 );
	static string Minutes( long seconds ) => SuperuserArgumentParser.Whole( seconds / 60 ) + ":" + Pad( seconds % 60 );
	static string Zone( long minutes ) => (minutes < 0 ? "-" : "+") + Pad( Math.Abs( minutes ) / 60 ) + ":" + Pad( Math.Abs( minutes ) % 60 );

	// Callers check field boundaries and limit every run to 16 digits before scanning.
	static long Digits( string text, int start, int count )
	{
		long n = 0;
		for ( var i = start; i < start + count; i++ )
		{
			if ( text[i] < '0' || text[i] > '9' ) return -1;
			n = n * 10 + (text[i] - '0');
		}
		return n;
	}

	static long ParseZone( string text, int start )
	{
		if ( text.Length == start + 1 && text[start] == 'Z' ) return 0;
		if ( text.Length != start + 6 || (text[start] != '+' && text[start] != '-') || text[start + 3] != ':' ) return 841;
		var hours = Digits( text, start + 1, 2 );
		var minutes = Digits( text, start + 4, 2 );
		if ( hours < 0 || minutes < 0 || minutes > 59 || hours * 60 + minutes > 840 ) return 841;
		return (hours * 60 + minutes) * (text[start] == '-' ? -1 : 1);
	}

	static long ParseIso( string text )
	{
		if ( text.Length != 10 && text.Length != 20 && text.Length != 25 ) return InvalidUnix;
		if ( text[4] != '-' || text[7] != '-' ) return InvalidUnix;
		var day = DayIndex( Digits( text, 0, 4 ), Digits( text, 5, 2 ), Digits( text, 8, 2 ) );
		if ( day < 0 ) return InvalidUnix;
		var midnight = FirstUnix + day * Day;
		if ( text.Length == 10 ) return midnight;
		if ( text[10] != 'T' || text[13] != ':' || text[16] != ':' ) return InvalidUnix;
		var hour = Digits( text, 11, 2 );
		var minute = Digits( text, 14, 2 );
		var second = Digits( text, 17, 2 );
		var zone = ParseZone( text, 19 );
		if ( hour < 0 || hour > 23 || minute < 0 || minute > 59 || second < 0 || second > 59 || zone > 840 ) return InvalidUnix;
		var unix = midnight + hour * 3600 + minute * 60 + second - zone * 60;
		return unix < FirstUnix || unix > LastUnix ? InvalidUnix : unix;
	}

	static long ParseClock( string text )
	{
		if ( text.Length < 4 || text.Length > 22 ) return -1;
		var first = text.IndexOf( ':' );
		if ( first < 1 || first > 16 || text.Length != first + 3 && text.Length != first + 6 ) return -1;
		var major = Digits( text, 0, first );
		var minor = Digits( text, first + 1, 2 );
		if ( major < 0 || major > Limit / 60 || minor < 0 || minor > 59 ) return -1;
		var n = major * 60 + minor;
		if ( text.Length == first + 6 )
		{
			var seconds = Digits( text, first + 4, 2 );
			if ( text[first + 3] != ':' || seconds < 0 || seconds > 59 ) return -1;
			n = n * 60 + seconds;
		}
		return n > Limit ? -1 : n;
	}

	static long ParseCompound( string text )
	{
		if ( text.Length < 2 || text.Length > 85 ) return -1;
		long total = 0;
		var previous = Limit;
		var start = 0;
		for ( var i = 0; i < text.Length; i++ )
		{
			var c = text[i];
			if ( c >= '0' && c <= '9' ) continue;
			var unit = c == 'w' ? 604800 : c == 'd' ? 86400 : c == 'h' ? 3600 : c == 'm' ? 60 : c == 's' ? 1 : 0;
			if ( unit == 0 || unit >= previous || i == start || i - start > 16 || text[start] == '0' ) return -1;
			var amount = Digits( text, start, i - start );
			if ( amount > (Limit - total) / unit ) return -1;
			total += amount * unit;
			previous = unit;
			start = i + 1;
		}
		return start == text.Length ? total : -1;
	}

	static SBValue CalendarWindow( string name, List<SBValue> args )
	{
		var offset = Offset( args, name == "date.add_months" || name == "date.at_time" || name == "schedule.next_daily" ? 2 : 3 );
		var local = Local( Read( args, 0 ), offset );
		var day = local / Day;
		var now = local % Day;
		var target = name == "date.add_months" ? now : Read( args, name == "schedule.next_weekly" || name == "schedule.next_monthly" ? 2 : 1, 0, Day - 1 );
		if ( name == "date.at_time" ) return Instant( day * Day + target, offset );
		if ( name == "schedule.in_hours" )
		{
			var end = Read( args, 2, 0, Day );
			return SBDataValue.Bool( target <= end ? now >= target && now < end : now >= target || now < end );
		}
		if ( name == "schedule.next_daily" ) return Instant( (day + (target <= now ? 1 : 0)) * Day + target, offset );
		if ( name == "schedule.next_weekly" )
		{
			var weekdays = args[1].Text;
			if ( weekdays.Length < 1 || weekdays.Length > 7 ) throw new Exception( "Select one to seven weekdays." );
			long ahead = 7;
			for ( var i = 0; i < weekdays.Length; i++ )
			{
				var weekday = weekdays[i] - '1';
				if ( weekday < 0 || weekday > 6 ) throw new Exception( "Weekday digits must be 1 through 7." );
				var distance = (weekday + 7 - day % 7) % 7;
				ahead = Math.Min( ahead, distance == 0 && target <= now ? 7L : distance );
			}
			return Instant( (day + ahead) * Day + target, offset );
		}
		var year = Year( day );
		var month = Month( year, day );
		var index = (year - 1) * 12 + month - 1;
		if ( name == "date.add_months" )
			return Instant( InMonth( index + Read( args, 1 ), day - DayIndex( year, month, 1 ) + 1, now ), offset );
		var requested = Read( args, 1, 1, 31 );
		var candidate = InMonth( index, requested, target );
		return Instant( candidate > local ? candidate : InMonth( index + 1, requested, target ), offset );
	}

	static long InMonth( long index, long requested, long clock )
	{
		if ( index < 0 || index >= 9999 * 12 ) throw new Exception( "Month outside years 1-9999." );
		var year = 1 + index / 12;
		var month = 1 + index % 12;
		return DayIndex( year, month, Math.Min( requested, Days( year, month ) ) ) * Day + clock;
	}

	// Floor division keeps the same phase before the anchor. All intermediates fit
	// in long: inputs have magnitude at most 10^15 and period is strictly positive.
	static long Bucket( long delta, long period ) => delta / period - (delta % period < 0 ? 1 : 0);

	static SBValue Period( string name, List<SBValue> args )
	{
		var crossings = name == "schedule.crossings";
		var now = Read( args, crossings ? 1 : 0 );
		var period = Read( args, crossings ? 2 : 1, 1 );
		var anchor = Optional( args, crossings ? 3 : 2 );
		var bucket = Bucket( now - anchor, period );
		var result = crossings ? Math.Max( 0L, bucket - Bucket( Read( args, 0 ) - anchor, period ) )
			: anchor + (bucket + (name == "schedule.next_period" ? 1 : 0)) * period;
		if ( result < -Limit || result > Limit ) throw new Exception( "Schedule result out of range." );
		return SBDataValue.Int( result );
	}
}
