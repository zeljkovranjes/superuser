/// <summary>Pure stack, weight, dictionary bag, slot row and 2D grid inventory helpers.</summary>
public static class SBRoleplayInventory
{
	public static SBValue Call( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "inventory.stacks_needed":
				var qty = SBRoleplay.NonnegInt( args, 0 );
				var maxStack = SBRoleplay.PosInt( args, 1 );
				return SBDataValue.Int( qty == 0 ? 0 : (qty - 1) / maxStack + 1 );
			case "inventory.stack_split":
				var total = SBRoleplay.NonnegInt( args, 0 );
				var take = SBRoleplay.NonnegInt( args, 1 );
				var minKeep = SBRoleplay.OptInt( args, 2, 0, 0, SBRoleplay.Limit );
				return SBDataValue.Int( Math.Max( 0L, Math.Min( take, total - minKeep ) ) );
			case "inventory.merge_stacks":
				var source = SBRoleplay.NonnegInt( args, 0 );
				var target = SBRoleplay.NonnegInt( args, 1 );
				var stackCap = SBRoleplay.PosInt( args, 2 );
				if ( target > stackCap ) throw new Exception( "Target stack exceeds max_stack." );
				return SBDataValue.Int( Math.Min( source, stackCap - target ) );
			case "inventory.total_weight":
				return SBRoleplay.CheckedNumber( TotalWeight( SBRoleplay.ReadText( args, 0 ), SBRoleplay.ReadText( args, 1 ) ), "Total weight out of range." );
			case "inventory.can_carry":
				return SBDataValue.Bool( CanCarry( args ) );
			case "inventory.carry_max":
				return SBDataValue.Int( CarryMax( args ) );
			case "inventory.encumbrance":
				var weight = SBRoleplay.NonnegNumber( args, 0 );
				var soft = SBRoleplay.NonnegNumber( args, 1 );
				var hard = SBRoleplay.PosNumber( args, 2 );
				if ( soft >= hard ) throw new Exception( "Encumbrance soft_limit must be below hard_limit." );
				if ( weight <= soft ) return SBDataValue.Number( 0 );
				if ( weight >= hard ) return SBDataValue.Number( 1 );
				return SBRoleplay.CheckedNumber( (weight - soft) / (hard - soft), "Encumbrance out of range." );
			case "inventory.dict_count":
				return SBDataValue.Int( DictCount( SBRoleplay.ReadText( args, 0 ) ) );
			case "inventory.dict_get":
				return SBDataValue.Int( DictGet( SBRoleplay.ReadText( args, 0 ), NonemptyItem( SBRoleplay.ReadText( args, 1 ) ) ) );
			case "inventory.dict_add":
				return SBDataValue.Text( DictAdd( SBRoleplay.ReadText( args, 0 ), NonemptyItem( SBRoleplay.ReadText( args, 1 ) ), SBRoleplay.NonnegInt( args, 2 ), (int)SBRoleplay.OptInt( args, 3, SBVm.MaximumItems, 1, SBVm.MaximumItems ), SBRoleplay.OptInt( args, 4, SBRoleplay.Limit, 1, SBRoleplay.Limit ) ) );
			case "inventory.dict_take":
				return SBDataValue.Text( DictTake( SBRoleplay.ReadText( args, 0 ), NonemptyItem( SBRoleplay.ReadText( args, 1 ) ), SBRoleplay.NonnegInt( args, 2 ) ) );
			case "inventory.dict_has_all":
				return SBDataValue.Bool( DictHasAll( SBRoleplay.ReadText( args, 0 ), SBRoleplay.ReadText( args, 1 ) ) );
			case "inventory.dict_craft":
				return SBDataValue.Text( DictCraft( SBRoleplay.ReadText( args, 0 ), SBRoleplay.ReadText( args, 1 ), NonemptyItem( SBRoleplay.ReadText( args, 2 ) ), SBRoleplay.NonnegInt( args, 3 ), (int)SBRoleplay.OptInt( args, 4, SBVm.MaximumItems, 1, SBVm.MaximumItems ), SBRoleplay.OptInt( args, 5, SBRoleplay.Limit, 1, SBRoleplay.Limit ) ) );
			case "inventory.slot_add":
				return SBDataValue.Text( SlotAdd( SBRoleplay.ReadText( args, 0 ), NonemptyItem( SBRoleplay.ReadText( args, 1 ) ), SBRoleplay.NonnegInt( args, 2 ), (int)SBRoleplay.BoundedInt( args, 3, 1, SBVm.MaximumItems ), SBRoleplay.PosInt( args, 4 ) ) );
			case "inventory.slot_take":
				return SBDataValue.Text( SlotTake( SBRoleplay.ReadText( args, 0 ), NonemptyItem( SBRoleplay.ReadText( args, 1 ) ), SBRoleplay.NonnegInt( args, 2 ) ) );
			case "inventory.slot_count":
				return SBDataValue.Int( SlotCount( SBRoleplay.ReadText( args, 0 ), SBRoleplay.OptText( args, 1, "" ) ) );
			case "inventory.grid_fits":
				return SBDataValue.Bool( GridFits( SBRoleplay.ReadText( args, 0 ), (int)SBRoleplay.BoundedInt( args, 1, 1, 16 ), (int)SBRoleplay.BoundedInt( args, 2, 1, 16 ), SBRoleplay.PosInt( args, 3 ), SBRoleplay.PosInt( args, 4 ), SBRoleplay.NonnegInt( args, 5 ), SBRoleplay.NonnegInt( args, 6 ) ) );
			case "inventory.grid_place":
				return SBDataValue.Text( GridPlace( SBRoleplay.ReadText( args, 0 ), (int)SBRoleplay.BoundedInt( args, 1, 1, 16 ), (int)SBRoleplay.BoundedInt( args, 2, 1, 16 ), (int)SBRoleplay.BoundedInt( args, 3, 1, 16 ), (int)SBRoleplay.BoundedInt( args, 4, 1, 16 ), (int)SBRoleplay.BoundedInt( args, 5, 0, 15 ), (int)SBRoleplay.BoundedInt( args, 6, 0, 15 ), SBRoleplay.OptBool( args, 7, true ) ) );
		}
		throw new Exception( "Unknown inventory operation." );
	}

	static string NonemptyItem( string item )
	{
		if ( item.Length == 0 ) throw new Exception( "Item identifier cannot be empty." );
		return item;
	}

	static double TotalWeight( string countRow, string weightRow )
	{
		var counts = SBRoleplay.PackedNumbers( countRow, true );
		var weights = SBRoleplay.PackedNumbers( weightRow, true );
		if ( counts.Count != weights.Count ) throw new Exception( "Counts and weights must have the same length." );
		double total = 0;
		double c = 0;
		for ( var i = 0; i < counts.Count; i++ )
		{
			var term = counts[i] * weights[i];
			if ( !double.IsFinite( term ) || term > SuperuserArgumentParser.MaximumMagnitude )
				throw new Exception( "Total weight out of range." );
			var y = term - c;
			var t = total + y;
			c = (t - total) - y;
			total = t;
		}
		return total;
	}

	static int Point( string text )
	{
		var dot = text.IndexOf( '.' );
		return dot < 0 ? text.Length : dot;
	}

	static long Column( string text, int point, int column )
	{
		if ( column > 0 ) return point + column < text.Length ? text[point + column] - '0' : 0;
		var start = text[0] == '+' || text[0] == '-' ? 1 : 0;
		long whole = 0;
		for ( var i = start; i < point; i++ ) whole = whole * 10 + (text[i] - '0');
		return whole;
	}

	// Floor(max - current - item * count) >= 0 on plain nonnegative decimal strings.
	static bool CanCarryExact( string curText, double cur, string itemText, double item, long count, string maxText, double max )
	{
		if ( cur > max ) return false;
		if ( count == 0 || item == 0 ) return true;
		var a = max == 0 ? "0" : maxText;
		var b = cur == 0 ? "0" : curText;
		var c = itemText;
		var pa = Point( a );
		var pb = Point( b );
		var pc = Point( c );
		var wholeMax = Column( a, pa, 0 );
		var wholeItem = Column( c, pc, 0 );
		if ( wholeItem > 0 && count > wholeMax / wholeItem ) return false;
		var last = Math.Max( a.Length - pa, Math.Max( b.Length - pb, c.Length - pc ) ) - 1;
		long carry = 0;
		for ( var i = last; i > 0; i-- )
		{
			carry += Column( a, pa, i ) - Column( b, pb, i ) - Column( c, pc, i ) * count;
			carry = (carry < 0 ? carry - 9 : carry) / 10;
		}
		return wholeMax - Column( b, pb, 0 ) - wholeItem * count + carry >= 0;
	}

	static bool CanCarry( List<SBValue> args )
	{
		var cur = SBRoleplay.NonnegNumber( args, 0 );
		var item = SBRoleplay.NonnegNumber( args, 1 );
		var qty = SBRoleplay.NonnegInt( args, 2 );
		var max = SBRoleplay.NonnegNumber( args, 3 );
		return CanCarryExact( args[0].Text, cur, args[1].Text, item, qty, args[3].Text, max );
	}

	static long CarryMax( List<SBValue> args )
	{
		var cur = SBRoleplay.NonnegNumber( args, 0 );
		var item = SBRoleplay.PosNumber( args, 1 );
		var max = SBRoleplay.NonnegNumber( args, 2 );
		var limit = SBRoleplay.OptInt( args, 3, SBRoleplay.Limit, 0, SBRoleplay.Limit );
		if ( cur > max || limit == 0 ) return 0;
		// Adjacent doubles can be many item weights apart. Bound correction to 50 exact comparisons.
		var low = 0L;
		var high = limit;
		while ( low < high )
		{
			var mid = low + (high - low + 1) / 2;
			if ( CanCarryExact( args[0].Text, cur, args[1].Text, item, mid, args[2].Text, max ) ) low = mid;
			else high = mid - 1;
		}
		return low;
	}

	static void ParseBag( string data, List<string> keys, List<long> counts )
	{
		var root = SBDatasetJson.Parse( data );
		if ( root is null || root.Kind != "object" ) throw new Exception( "Expected a JSON inventory dictionary." );
		for ( var i = 0; i < root.Keys.Count; i++ )
		{
			var key = root.Keys[i];
			var child = root.Children[i];
			if ( key.Length == 0 || child.Kind != "string" || child.Value.Length > 19 || !SuperuserArgumentParser.IsInteger( child.Value ) )
				throw new Exception( "Inventory dictionary values must be nonnegative integer strings." );
			var count = SuperuserArgumentParser.ReadInteger( child.Value );
			if ( count < 0 || count > SBRoleplay.Limit ) throw new Exception( "Inventory count out of range." );
			keys.Add( key );
			counts.Add( count );
		}
	}

	static string SerializeBag( List<string> keys, List<long> counts )
	{
		var values = new List<string>( counts.Count );
		for ( var i = 0; i < counts.Count; i++ ) values.Add( SuperuserArgumentParser.Whole( counts[i] ) );
		return SBDatasetJsonWriter.Strings( keys, values );
	}

	static long DictCount( string data )
	{
		var keys = new List<string>();
		var counts = new List<long>();
		ParseBag( data, keys, counts );
		long total = 0;
		foreach ( var count in counts )
		{
			if ( count > SBRoleplay.Limit - total ) throw new Exception( "Inventory total exceeds VM range." );
			total += count;
		}
		return total;
	}

	static long DictGet( string data, string item )
	{
		var keys = new List<string>();
		var counts = new List<long>();
		ParseBag( data, keys, counts );
		var idx = keys.IndexOf( item );
		return idx < 0 ? 0 : counts[idx];
	}

	static string DictAdd( string data, string item, long amount, int maxTypes, long maxStack )
	{
		var keys = new List<string>();
		var counts = new List<long>();
		ParseBag( data, keys, counts );
		if ( amount == 0 ) return SerializeBag( keys, counts );
		var idx = keys.IndexOf( item );
		if ( idx >= 0 )
		{
			if ( amount > maxStack - counts[idx] ) throw new Exception( "Item count exceeds max_stack." );
			counts[idx] += amount;
		}
		else
		{
			if ( keys.Count >= maxTypes ) throw new Exception( "Inventory exceeds max_types." );
			if ( amount > maxStack ) throw new Exception( "Item count exceeds max_stack." );
			keys.Add( item );
			counts.Add( amount );
		}
		return SerializeBag( keys, counts );
	}

	static string DictTake( string data, string item, long amount )
	{
		var keys = new List<string>();
		var counts = new List<long>();
		ParseBag( data, keys, counts );
		if ( amount == 0 ) return SerializeBag( keys, counts );
		var idx = keys.IndexOf( item );
		if ( idx < 0 || counts[idx] < amount ) throw new Exception( "Not enough items in inventory." );
		counts[idx] -= amount;
		if ( counts[idx] == 0 )
		{
			keys.RemoveAt( idx );
			counts.RemoveAt( idx );
		}
		return SerializeBag( keys, counts );
	}

	static bool DictHasAll( string bagData, string recipeData )
	{
		var keys = new List<string>();
		var counts = new List<long>();
		ParseBag( bagData, keys, counts );
		var reqKeys = new List<string>();
		var reqCounts = new List<long>();
		ParseBag( recipeData, reqKeys, reqCounts );
		for ( var i = 0; i < reqKeys.Count; i++ )
		{
			if ( reqCounts[i] == 0 ) continue;
			var idx = keys.IndexOf( reqKeys[i] );
			if ( idx < 0 || counts[idx] < reqCounts[i] ) return false;
		}
		return true;
	}

	static string DictCraft( string bagData, string recipeData, string outputItem, long outputQty, int maxTypes, long maxStack )
	{
		var keys = new List<string>();
		var counts = new List<long>();
		ParseBag( bagData, keys, counts );
		var reqKeys = new List<string>();
		var reqCounts = new List<long>();
		ParseBag( recipeData, reqKeys, reqCounts );
		for ( var i = 0; i < reqKeys.Count; i++ )
		{
			if ( reqCounts[i] == 0 ) continue;
			var idx = keys.IndexOf( reqKeys[i] );
			if ( idx < 0 || counts[idx] < reqCounts[i] ) throw new Exception( "Missing crafting ingredients." );
			counts[idx] -= reqCounts[i];
			if ( counts[idx] == 0 )
			{
				keys.RemoveAt( idx );
				counts.RemoveAt( idx );
			}
		}
		if ( outputQty > 0 )
		{
			var outIdx = keys.IndexOf( outputItem );
			if ( outIdx >= 0 )
			{
				if ( outputQty > maxStack - counts[outIdx] ) throw new Exception( "Crafted output exceeds max_stack." );
				counts[outIdx] += outputQty;
			}
			else
			{
				if ( keys.Count >= maxTypes ) throw new Exception( "Crafted output exceeds max_types." );
				if ( outputQty > maxStack ) throw new Exception( "Crafted output exceeds max_stack." );
				keys.Add( outputItem );
				counts.Add( outputQty );
			}
		}
		return SerializeBag( keys, counts );
	}

	static void ParseSlots( string row, List<string> items, List<long> qtys )
	{
		var fields = SBDatasets.Fields( row );
		foreach ( var slot in fields )
		{
			if ( slot == "" )
			{
				items.Add( "" );
				qtys.Add( 0 );
				continue;
			}
			var space = slot.IndexOf( ' ' );
			if ( space <= 0 || space >= slot.Length - 1 ) throw new Exception( "Invalid inventory slot format." );
			var countText = slot.Substring( 0, space );
			if ( countText.Length > 18 || countText[0] == '0' ) throw new Exception( "Invalid slot stack quantity." );
			for ( var i = 0; i < countText.Length; i++ )
				if ( countText[i] < '0' || countText[i] > '9' ) throw new Exception( "Invalid slot stack quantity." );
			var qty = SuperuserArgumentParser.ReadInteger( countText );
			if ( qty <= 0 || qty > SBRoleplay.Limit ) throw new Exception( "Slot quantity out of range." );
			items.Add( slot.Substring( space + 1 ) );
			qtys.Add( qty );
		}
	}

	static string PackSlots( List<string> items, List<long> qtys )
	{
		var fields = new List<string>( items.Count );
		for ( var i = 0; i < items.Count; i++ )
			fields.Add( qtys[i] == 0 ? "" : SuperuserArgumentParser.Whole( qtys[i] ) + " " + items[i] );
		return SBDatasets.Pack( fields );
	}

	static string SlotAdd( string row, string item, long amount, int maxSlots, long maxStack )
	{
		var items = new List<string>();
		var qtys = new List<long>();
		ParseSlots( row, items, qtys );
		if ( items.Count > maxSlots ) throw new Exception( "Slot row exceeds max_slots." );
		var remaining = amount;
		for ( var i = 0; i < items.Count && remaining > 0; i++ )
		{
			if ( items[i] != item || qtys[i] >= maxStack ) continue;
			var add = Math.Min( remaining, maxStack - qtys[i] );
			qtys[i] += add;
			remaining -= add;
		}
		for ( var i = 0; i < items.Count && remaining > 0; i++ )
		{
			if ( qtys[i] != 0 ) continue;
			var add = Math.Min( remaining, maxStack );
			items[i] = item;
			qtys[i] = add;
			remaining -= add;
		}
		while ( remaining > 0 && items.Count < maxSlots )
		{
			var add = Math.Min( remaining, maxStack );
			items.Add( item );
			qtys.Add( add );
			remaining -= add;
		}
		if ( remaining > 0 ) throw new Exception( "Not enough inventory slot space." );
		return PackSlots( items, qtys );
	}

	static string SlotTake( string row, string item, long amount )
	{
		var items = new List<string>();
		var qtys = new List<long>();
		ParseSlots( row, items, qtys );
		long available = 0;
		for ( var i = 0; i < items.Count; i++ )
			if ( items[i] == item ) available += qtys[i];
		if ( available < amount ) throw new Exception( "Not enough items in slots." );
		var remaining = amount;
		for ( var i = 0; i < items.Count && remaining > 0; i++ )
		{
			if ( items[i] != item ) continue;
			var take = Math.Min( remaining, qtys[i] );
			qtys[i] -= take;
			if ( qtys[i] == 0 ) items[i] = "";
			remaining -= take;
		}
		return PackSlots( items, qtys );
	}

	static long SlotCount( string row, string item )
	{
		var items = new List<string>();
		var qtys = new List<long>();
		ParseSlots( row, items, qtys );
		long total = 0;
		for ( var i = 0; i < items.Count; i++ )
		{
			if ( item != "" && items[i] != item ) continue;
			if ( qtys[i] > SBRoleplay.Limit - total ) throw new Exception( "Inventory slot total exceeds VM range." );
			total += qtys[i];
		}
		return total;
	}

	static string ValidateGrid( string mask, int cols, int rows )
	{
		var total = cols * rows;
		if ( mask.Length == 0 ) return new string( '.', total );
		if ( mask.Length != total ) throw new Exception( "Grid mask length must match cols * rows." );
		for ( var i = 0; i < mask.Length; i++ )
			if ( mask[i] != '.' && mask[i] != '#' ) throw new Exception( "Grid mask may only contain '.' and '#' characters." );
		return mask;
	}

	static bool GridFits( string mask, int cols, int rows, long width, long height, long x, long y )
	{
		var grid = ValidateGrid( mask, cols, rows );
		if ( width > cols || height > rows || x > cols - width || y > rows - height ) return false;
		var w = (int)width;
		var h = (int)height;
		var ox = (int)x;
		var oy = (int)y;
		for ( var dy = 0; dy < h; dy++ )
		{
			var rowOffset = (oy + dy) * cols + ox;
			for ( var dx = 0; dx < w; dx++ )
				if ( grid[rowOffset + dx] != '.' ) return false;
		}
		return true;
	}

	static string GridPlace( string mask, int cols, int rows, int width, int height, int x, int y, bool fill )
	{
		var grid = ValidateGrid( mask, cols, rows );
		if ( x + width > cols || y + height > rows ) throw new Exception( "Item does not fit inside grid bounds." );
		var chars = grid.ToCharArray();
		var mark = fill ? '#' : '.';
		for ( var dy = 0; dy < height; dy++ )
		{
			var rowOffset = (y + dy) * cols + x;
			for ( var dx = 0; dx < width; dx++ )
			{
				if ( fill && chars[rowOffset + dx] != '.' ) throw new Exception( "Grid cells are already occupied." );
				chars[rowOffset + dx] = mark;
			}
		}
		return new string( chars );
	}
}
