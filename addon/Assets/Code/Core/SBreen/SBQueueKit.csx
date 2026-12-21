/// <summary>Pure FIFO queues, deques, stacks, waiting lists and packed-list algorithms over text.pack rows.</summary>
public static class SBQueueKit
{
	const long Prime = 2147483647L;
	const long Limit = (long)SuperuserArgumentParser.MaximumMagnitude;

	public static SBValue Call( string name, List<SBValue> args )
	{
		if ( name == "queue.valid" )
		{
			if ( args.Count != 1 || !SBChecker.Text( args[0].Kind ) ) throw new Exception( "Expected packed text." );
			return SBDataValue.Bool( SBDatasets.Unpack( args[0].Text, SBVm.MaximumText ) is not null );
		}
		foreach ( var arg in args ) ValidateArg( arg );
		if ( name.StartsWith( "queue." ) ) return Queue( name, args );
		if ( name.StartsWith( "deque." ) ) return Deque( name, args );
		if ( name.StartsWith( "stack." ) ) return Stack( name, args );
		if ( name.StartsWith( "waitlist." ) ) return Waitlist( name, args );
		if ( name.StartsWith( "pack." ) ) return Pack( name, args );
		throw new Exception( "Unknown queue kit operation." );
	}

	static void ValidateArg( SBValue arg )
	{
		if ( arg is null || !SBChecker.Matches( "scalar", arg.Kind ) ) throw new Exception( "Queue kit arguments must be scalars." );
		if ( !SBDatasets.ValidText( arg.Text ) ) throw new Exception( "Expected well-formed Unicode within 4096 characters." );
		if ( arg.Kind == "bool" && arg.Text != "true" && arg.Text != "false" ) throw new Exception( "Invalid boolean." );
		if ( arg.Kind == "int" )
		{
			if ( !SuperuserArgumentParser.IsInteger( arg.Text ) ) throw new Exception( "Expected an integer." );
			if ( Math.Abs( SuperuserArgumentParser.ReadInteger( arg.Text ) ) > Limit ) throw new Exception( "Integer out of range." );
		}
		else if ( arg.Kind == "number" )
		{
			if ( !SuperuserArgumentParser.IsNumber( arg.Text ) ) throw new Exception( "Expected a plain decimal." );
			var n = SuperuserArgumentParser.ReadNumber( arg.Text );
			if ( !double.IsFinite( n ) || Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Number out of range." );
		}
	}

	static string TextArg( SBValue arg )
	{
		if ( !SBChecker.Text( arg.Kind ) ) throw new Exception( "Expected text." );
		return arg.Text;
	}

	static long IntArg( SBValue arg )
	{
		if ( arg.Kind != "int" ) throw new Exception( "Expected an integer." );
		return SuperuserArgumentParser.ReadInteger( arg.Text );
	}

	static int BoundedInt( SBValue arg, int min, int max, string label )
	{
		var n = IntArg( arg );
		if ( n < min || n > max ) throw new Exception( label + " must be between " + min + " and " + max + "." );
		return (int)n;
	}

	static long NonNegativeInt( SBValue arg, string label )
	{
		var n = IntArg( arg );
		if ( n < 0 ) throw new Exception( label + " must be nonnegative." );
		return n;
	}

	static bool BoolArg( List<SBValue> args, int index, bool fallback )
	{
		if ( index >= args.Count ) return fallback;
		if ( args[index].Kind != "bool" ) throw new Exception( "Expected a boolean." );
		return args[index].Text == "true";
	}

	static double NumberArg( SBValue arg )
	{
		if ( !SBChecker.Number( arg.Kind ) ) throw new Exception( "Expected a number." );
		return SuperuserArgumentParser.ReadNumber( arg.Text );
	}

	static int FieldSize( string text )
	{
		var n = text.Length;
		return n + (n < 10 ? 3 : n < 100 ? 4 : n < 1000 ? 5 : 6);
	}

	static List<string> Row( SBValue arg ) => SBDatasets.Fields( TextArg( arg ) );

	static SBValue Packed( List<string> items ) => SBDataValue.Text( SBDatasets.Pack( items ) );

	static SBValue Queue( string name, List<SBValue> args )
	{
		var items = Row( args[0] );
		switch ( name )
		{
			case "queue.count": return SBDataValue.Int( items.Count );
			case "queue.push":
				SBDatasets.CheckCount( items.Count + 1 );
				items.Add( args[1].Text );
				return Packed( items );
			case "queue.peek": return SBDataValue.Text( items.Count == 0 ? "" : items[0] );
			case "queue.pop":
				if ( items.Count == 0 ) return SBDataValue.Text( "" );
				items.RemoveAt( 0 );
				return Packed( items );
			case "queue.take":
			{
				var n = (int)Math.Min( NonNegativeInt( args[1], "Take count" ), items.Count );
				return Packed( items.GetRange( 0, n ) );
			}
			case "queue.drop":
			{
				var n = (int)Math.Min( NonNegativeInt( args[1], "Drop count" ), items.Count );
				return Packed( items.GetRange( n, items.Count - n ) );
			}
			case "queue.push_bounded":
			{
				var capacity = BoundedInt( args[2], 1, SBVm.MaximumItems, "Capacity" );
				var keep = Math.Min( items.Count, capacity - 1 );
				var start = items.Count - keep;
				var result = items.GetRange( start, keep );
				result.Add( args[1].Text );
				return Packed( result );
			}
			case "queue.interleave":
			{
				var right = Row( args[1] );
				SBDatasets.CheckCount( items.Count + right.Count );
				var result = new List<string>( items.Count + right.Count );
				var limit = Math.Max( items.Count, right.Count );
				for ( var i = 0; i < limit; i++ )
				{
					if ( i < items.Count ) result.Add( items[i] );
					if ( i < right.Count ) result.Add( right[i] );
				}
				return Packed( result );
			}
			case "queue.batch_count":
			{
				var size = BoundedInt( args[1], 1, SBVm.MaximumItems, "Batch size" );
				return SBDataValue.Int( items.Count == 0 ? 0 : (items.Count + size - 1) / size );
			}
			case "queue.batch_at":
			{
				var size = BoundedInt( args[1], 1, SBVm.MaximumItems, "Batch size" );
				var index = NonNegativeInt( args[2], "Batch index" );
				var batches = items.Count == 0 ? 0 : (items.Count + size - 1) / size;
				if ( index >= batches ) return SBDataValue.Text( "" );
				var start = (int)index * size;
				var take = Math.Min( size, items.Count - start );
				return Packed( items.GetRange( start, take ) );
			}
		}
		throw new Exception( "Unknown queue operation." );
	}

	static SBValue Deque( string name, List<SBValue> args )
	{
		var items = Row( args[0] );
		switch ( name )
		{
			case "deque.push_front":
				SBDatasets.CheckCount( items.Count + 1 );
				items.Insert( 0, args[1].Text );
				return Packed( items );
			case "deque.peek_back": return SBDataValue.Text( items.Count == 0 ? "" : items[items.Count - 1] );
			case "deque.pop_back":
				if ( items.Count == 0 ) return SBDataValue.Text( "" );
				items.RemoveAt( items.Count - 1 );
				return Packed( items );
			case "deque.take_back":
			{
				var n = (int)Math.Min( NonNegativeInt( args[1], "Take count" ), items.Count );
				return Packed( items.GetRange( items.Count - n, n ) );
			}
			case "deque.drop_back":
			{
				var n = (int)Math.Min( NonNegativeInt( args[1], "Drop count" ), items.Count );
				return Packed( items.GetRange( 0, items.Count - n ) );
			}
			case "deque.push_front_bounded":
			{
				var capacity = BoundedInt( args[2], 1, SBVm.MaximumItems, "Capacity" );
				var keep = Math.Min( items.Count, capacity - 1 );
				var result = new List<string>( keep + 1 ) { args[1].Text };
				for ( var i = 0; i < keep; i++ ) result.Add( items[i] );
				return Packed( result );
			}
			case "deque.rotate":
			{
				var steps = IntArg( args[1] );
				if ( items.Count <= 1 ) return Packed( items );
				var count = items.Count;
				var shift = (int)(((steps % count) + count) % count);
				if ( shift == 0 ) return Packed( items );
				var result = new List<string>( count );
				for ( var i = shift; i < count; i++ ) result.Add( items[i] );
				for ( var i = 0; i < shift; i++ ) result.Add( items[i] );
				return Packed( result );
			}
		}
		throw new Exception( "Unknown deque operation." );
	}

	static SBValue Stack( string name, List<SBValue> args )
	{
		var items = Row( args[0] );
		var count = items.Count;
		switch ( name )
		{
			case "stack.dup":
				if ( count == 0 ) return SBDataValue.Text( "" );
				SBDatasets.CheckCount( count + 1 );
				items.Add( items[count - 1] );
				return Packed( items );
			case "stack.swap":
			{
				if ( count < 2 ) throw new Exception( "Stack requires at least two items." );
				var top = items[count - 1];
				items[count - 1] = items[count - 2];
				items[count - 2] = top;
				return Packed( items );
			}
			case "stack.over":
				if ( count < 2 ) throw new Exception( "Stack requires at least two items." );
				SBDatasets.CheckCount( count + 1 );
				items.Add( items[count - 2] );
				return Packed( items );
			case "stack.rot":
			{
				if ( count < 3 ) throw new Exception( "Stack requires at least three items." );
				var third = items[count - 3];
				items[count - 3] = items[count - 2];
				items[count - 2] = items[count - 1];
				items[count - 1] = third;
				return Packed( items );
			}
			case "stack.peek_at":
			{
				var depth = NonNegativeInt( args[1], "Stack depth" );
				return SBDataValue.Text( depth >= count ? "" : items[count - 1 - (int)depth] );
			}
			case "stack.replace_top":
				if ( count == 0 ) items.Add( args[1].Text );
				else items[count - 1] = args[1].Text;
				return Packed( items );
			case "stack.unwind":
			{
				var marker = TextArg( args[1] );
				for ( var i = count - 1; i >= 0; i-- )
					if ( items[i] == marker ) return Packed( items.GetRange( 0, i + 1 ) );
				return SBDataValue.Text( "" );
			}
		}
		throw new Exception( "Unknown stack operation." );
	}

	static SBValue Waitlist( string name, List<SBValue> args )
	{
		var items = Row( args[0] );
		switch ( name )
		{
			case "waitlist.join":
			{
				var value = args[1].Text;
				if ( items.Contains( value ) ) return Packed( items );
				SBDatasets.CheckCount( items.Count + 1 );
				items.Add( value );
				return Packed( items );
			}
			case "waitlist.leave":
			{
				var idx = items.IndexOf( TextArg( args[1] ) );
				if ( idx >= 0 ) items.RemoveAt( idx );
				return Packed( items );
			}
			case "waitlist.position":
			{
				var idx = items.IndexOf( TextArg( args[1] ) );
				return SBDataValue.Int( idx < 0 ? 0 : idx + 1 );
			}
			case "waitlist.prioritize":
			{
				var value = args[1].Text;
				var idx = items.IndexOf( value );
				if ( idx >= 0 ) items.RemoveAt( idx );
				SBDatasets.CheckCount( items.Count + 1 );
				items.Insert( 0, value );
				return Packed( items );
			}
			case "waitlist.bump":
			{
				var target = TextArg( args[1] );
				var steps = IntArg( args[2] );
				var idx = items.IndexOf( target );
				if ( idx < 0 ) return Packed( items );
				var raw = (long)idx - steps;
				var dest = raw <= 0 ? 0 : raw >= items.Count - 1 ? items.Count - 1 : (int)raw;
				if ( dest != idx )
				{
					var entry = items[idx];
					items.RemoveAt( idx );
					items.Insert( dest, entry );
				}
				return Packed( items );
			}
			case "waitlist.next_after":
			{
				var current = TextArg( args[1] );
				if ( items.Count == 0 ) return SBDataValue.Text( "" );
				var idx = items.IndexOf( current );
				return SBDataValue.Text( idx < 0 ? items[0] : items[(idx + 1) % items.Count] );
			}
			case "waitlist.prev_before":
			{
				var current = TextArg( args[1] );
				if ( items.Count == 0 ) return SBDataValue.Text( "" );
				var idx = items.IndexOf( current );
				return SBDataValue.Text( idx < 0 ? items[items.Count - 1] : items[(idx - 1 + items.Count) % items.Count] );
			}
			case "waitlist.ready_batch":
			{
				var ready = new HashSet<string>( Row( args[1] ) );
				var count = NonNegativeInt( args[2], "Batch count" );
				var result = new List<string>();
				if ( count == 0 ) return SBDataValue.Text( "" );
				foreach ( var item in items )
				{
					if ( !ready.Contains( item ) ) continue;
					result.Add( item );
					if ( result.Count >= count ) break;
				}
				return Packed( result );
			}
			case "waitlist.defer_unready":
			{
				var ready = new HashSet<string>( Row( args[1] ) );
				var result = new List<string>( items.Count );
				foreach ( var item in items ) if ( ready.Contains( item ) ) result.Add( item );
				foreach ( var item in items ) if ( !ready.Contains( item ) ) result.Add( item );
				return Packed( result );
			}
			case "waitlist.deal":
			{
				var groups = BoundedInt( args[1], 1, SBVm.MaximumItems, "Group count" );
				var group = BoundedInt( args[2], 0, groups - 1, "Group index" );
				var result = new List<string>();
				for ( var i = group; i < items.Count; i += groups ) result.Add( items[i] );
				return Packed( result );
			}
		}
		throw new Exception( "Unknown waitlist operation." );
	}

	static SBValue Pack( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "pack.of":
			{
				if ( args.Count > 4 ) throw new Exception( "pack.of accepts at most four arguments." );
				var items = new List<string>( args.Count );
				foreach ( var arg in args ) items.Add( arg.Text );
				return Packed( items );
			}
			case "pack.repeat":
			{
				var text = args[0].Text;
				var count = BoundedInt( args[1], 0, SBVm.MaximumItems, "Repeat count" );
				if ( count == 0 ) return SBDataValue.Text( "" );
				SBDatasets.CheckSize( count * FieldSize( text ) );
				var items = new List<string>( count );
				for ( var i = 0; i < count; i++ ) items.Add( text );
				return Packed( items );
			}
			case "pack.range":
			{
				var start = IntArg( args[0] );
				var count = BoundedInt( args[1], 0, SBVm.MaximumItems, "Range count" );
				var step = args.Count > 2 ? IntArg( args[2] ) : 1L;
				if ( count == 0 ) return SBDataValue.Text( "" );
				var end = start + (count - 1L) * step;
				if ( Math.Abs( end ) > Limit ) throw new Exception( "Range value out of range." );
				var items = new List<string>( count );
				for ( var i = 0; i < count; i++ ) items.Add( SuperuserArgumentParser.Whole( start + i * step ) );
				return Packed( items );
			}
		}

		var values = Row( args[0] );
		switch ( name )
		{
			case "pack.last_index": return SBDataValue.Int( values.LastIndexOf( TextArg( args[1] ) ) );
			case "pack.find_prefix":
			{
				var prefix = TextArg( args[1] );
				var mode = BoolArg( args, 2, false ) ? System.StringComparison.OrdinalIgnoreCase : System.StringComparison.Ordinal;
				for ( var i = 0; i < values.Count; i++ )
					if ( values[i].StartsWith( prefix, mode ) ) return SBDataValue.Int( i );
				return SBDataValue.Int( -1 );
			}
			case "pack.remove_all":
			{
				var target = TextArg( args[1] );
				var result = new List<string>( values.Count );
				foreach ( var item in values ) if ( item != target ) result.Add( item );
				return Packed( result );
			}
			case "pack.replace_all":
			{
				var find = TextArg( args[1] );
				var replacement = args[2].Text;
				for ( var i = 0; i < values.Count; i++ )
					if ( values[i] == find ) values[i] = replacement;
				return Packed( values );
			}
			case "pack.dedupe_runs":
			{
				var result = new List<string>( values.Count );
				for ( var i = 0; i < values.Count; i++ )
					if ( i == 0 || values[i] != values[i - 1] ) result.Add( values[i] );
				return Packed( result );
			}
			case "pack.frequencies":
			{
				var keys = new List<string>();
				var counts = new Dictionary<string, int>();
				foreach ( var item in values )
				{
					if ( counts.ContainsKey( item ) ) counts[item]++;
					else { keys.Add( item ); counts.Add( item, 1 ); }
				}
				var countText = new List<string>( keys.Count );
				foreach ( var key in keys ) countText.Add( SuperuserArgumentParser.Whole( counts[key] ) );
				return SBDataValue.Text( SBDatasetJsonWriter.Strings( keys, countText ) );
			}
			case "pack.mode":
			{
				if ( values.Count == 0 ) return SBDataValue.Text( "" );
				var counts = new Dictionary<string, int>();
				foreach ( var item in values ) counts[item] = counts.ContainsKey( item ) ? counts[item] + 1 : 1;
				var best = values[0];
				var bestCount = 0;
				foreach ( var item in values )
				{
					var c = counts[item];
					if ( c > bestCount ) { best = item; bestCount = c; }
				}
				return SBDataValue.Text( best );
			}
			case "pack.same_bag":
			{
				var right = Row( args[1] );
				if ( values.Count != right.Count ) return SBDataValue.Bool( false );
				var counts = new Dictionary<string, int>();
				foreach ( var item in values ) counts[item] = counts.ContainsKey( item ) ? counts[item] + 1 : 1;
				foreach ( var item in right )
				{
					if ( !counts.ContainsKey( item ) || counts[item] == 0 ) return SBDataValue.Bool( false );
					counts[item]--;
				}
				return SBDataValue.Bool( true );
			}
			case "pack.sort_numbers":
			{
				var desc = BoolArg( args, 1, false );
				var numbers = ParseNumbers( values );
				return Packed( SortByKeys( values, null, numbers, true, desc ) );
			}
			case "pack.sort_by":
			{
				var keys = Row( args[1] );
				if ( keys.Count != values.Count ) throw new Exception( "Values and keys must have the same length." );
				var numeric = BoolArg( args, 2, false );
				var desc = BoolArg( args, 3, false );
				var numbers = numeric ? ParseNumbers( keys ) : null;
				return Packed( SortByKeys( values, keys, numbers, numeric, desc ) );
			}
			case "pack.shuffle":
			{
				var seed = IntArg( args[1] );
				for ( var i = values.Count - 1; i > 0; i-- )
				{
					var j = (int)(Mix( seed, i ) % (i + 1));
					var swap = values[i];
					values[i] = values[j];
					values[j] = swap;
				}
				return Packed( values );
			}
			case "pack.weighted_pick":
			{
				if ( values.Count == 0 ) throw new Exception( "Expected at least one item." );
				var weightText = Row( args[1] );
				if ( weightText.Count != values.Count ) throw new Exception( "Items and weights must have the same length." );
				var unit = NumberArg( args[2] );
				if ( unit < 0 || unit >= 1 ) throw new Exception( "Unit sample must be in [0, 1)." );
				var weights = ParseNumbers( weightText );
				var total = 0.0;
				var lastPositive = -1;
				for ( var i = 0; i < weights.Count; i++ )
				{
					var w = weights[i];
					if ( w < 0 ) throw new Exception( "Weights must be nonnegative." );
					total += w;
					if ( w > 0 ) lastPositive = i;
				}
				if ( !double.IsFinite( total ) || total <= 0 || lastPositive < 0 ) throw new Exception( "Total weight must be positive." );
				var target = unit * total;
				var running = 0.0;
				for ( var i = 0; i < weights.Count; i++ )
				{
					if ( weights[i] == 0 ) continue;
					running += weights[i];
					if ( running > target ) return SBDataValue.Text( values[i] );
				}
				return SBDataValue.Text( values[lastPositive] );
			}
		}
		throw new Exception( "Unknown packed-list operation." );
	}

	static List<double> ParseNumbers( List<string> fields )
	{
		var numbers = new List<double>( fields.Count );
		foreach ( var field in fields ) numbers.Add( SBDatasets.DecimalValue( field ) );
		return numbers;
	}

	static List<string> SortByKeys( List<string> values, List<string> keys, List<double> numbers, bool numeric, bool desc )
	{
		var n = values.Count;
		var order = new List<int>( n );
		for ( var i = 0; i < n; i++ ) order.Add( i );
		order.Sort( ( a, b ) =>
		{
			var cmp = numeric ? numbers[a].CompareTo( numbers[b] ) : string.CompareOrdinal( keys[a], keys[b] );
			if ( desc ) cmp = -cmp;
			return cmp != 0 ? cmp : a.CompareTo( b );
		} );
		var result = new List<string>( n );
		foreach ( var idx in order ) result.Add( values[idx] );
		return result;
	}

	static long Mix( long key, long n )
	{
		var h = ((key % Prime) * 48271L + n % Prime + 19937L) % Prime;
		if ( h < 0 ) h += Prime;
		h = ((h ^ (h >> 16)) * 73244475L) % Prime;
		h = ((h ^ (h >> 16)) * 73244475L) % Prime;
		return (h ^ (h >> 16)) % Prime;
	}
}
