/// <summary>Pure FIFO queues, deques, stacks, waiting lists and packed-list algorithms over text.pack rows (up to 32 items, 4096 characters).</summary>
public static class SBQueueKitCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 9, "queue.valid", "row:string", "bool", "True for a valid text.pack row of 0 to 32 items within 4096 UTF-16 units. Empty text is valid." );
		SBCatalog.Pure( 9, "queue.count", "row:string", "int", "Count items in a valid packed queue (0 for empty). Rejects malformed rows." );
		SBCatalog.Pure( 9, "queue.push", "row:string value:scalar", "string", "Append a scalar to the back of a packed queue. Start with empty text; rejects full queues." );
		SBCatalog.Pure( 9, "queue.peek", "row:string", "string", "Read the front item of a packed queue as text, or empty text if empty. Rejects malformed rows." );
		SBCatalog.Pure( 9, "queue.pop", "row:string", "string", "Remove the front item from a packed queue and return the remaining row, or empty text if empty." );
		SBCatalog.Pure( 9, "queue.take", "row:string count:int", "string", "Take up to count nonnegative items from the front of a queue as a packed row, clamping at length." );
		SBCatalog.Pure( 9, "queue.drop", "row:string count:int", "string", "Drop up to count nonnegative items from the front of a queue, returning the remaining packed row." );
		SBCatalog.Pure( 9, "queue.push_bounded", "row:string value:scalar capacity:int", "string", "Append a scalar to a FIFO window of capacity 1 to 32, evicting oldest front items to fit." );
		SBCatalog.Pure( 9, "queue.interleave", "first:string second:string", "string", "Alternate items from two packed queues (first then second), appending any leftover tail within limits." );
		SBCatalog.Pure( 9, "queue.batch_count", "row:string size:int", "int", "Count batches of size 1 to 32 needed to drain a packed queue (0 for empty)." );
		SBCatalog.Pure( 9, "queue.batch_at", "row:string size:int index:int", "string", "Extract zero-based batch index of size 1 to 32 items as a packed row, or empty text if past the end." );

		SBCatalog.Pure( 9, "deque.push_front", "row:string value:scalar", "string", "Prepend a scalar to the front of a packed deque. Start with empty text; rejects full deques." );
		SBCatalog.Pure( 9, "deque.peek_back", "row:string", "string", "Read the back item of a packed deque as text, or empty text if empty. Rejects malformed rows." );
		SBCatalog.Pure( 9, "deque.pop_back", "row:string", "string", "Remove the back item from a packed deque and return the remaining row, or empty text if empty." );
		SBCatalog.Pure( 9, "deque.take_back", "row:string count:int", "string", "Take up to count nonnegative items from the back in original order, clamping at length." );
		SBCatalog.Pure( 9, "deque.drop_back", "row:string count:int", "string", "Drop up to count nonnegative items from the back, returning the remaining packed row." );
		SBCatalog.Pure( 9, "deque.push_front_bounded", "row:string value:scalar capacity:int", "string", "Prepend a scalar to a recent-first window of capacity 1 to 32, evicting oldest back items to fit." );
		SBCatalog.Pure( 9, "deque.rotate", "row:string steps:int", "string", "Rotate a packed deque circularly: positive moves front to back, negative moves back to front." );

		SBCatalog.Pure( 9, "stack.dup", "row:string", "string", "Duplicate the top (last) item onto the stack. Empty stack stays empty; rejects full stacks." );
		SBCatalog.Pure( 9, "stack.swap", "row:string", "string", "Swap the top two items of a stack. Requires at least two items." );
		SBCatalog.Pure( 9, "stack.over", "row:string", "string", "Copy the second-from-top item onto the top of a stack. Requires at least two items and free capacity." );
		SBCatalog.Pure( 9, "stack.rot", "row:string", "string", "Rotate the top three stack items so the third-from-top moves to top (a, b, c becomes b, c, a)." );
		SBCatalog.Pure( 9, "stack.peek_at", "row:string depth:int", "string", "Read item at nonnegative depth from the top (0 is top/last), or empty text if out of range." );
		SBCatalog.Pure( 9, "stack.replace_top", "row:string value:scalar", "string", "Replace the top item of a stack with scalar text, or push if the stack is empty." );
		SBCatalog.Pure( 9, "stack.unwind", "row:string marker:string", "string", "Pop items from the top down until marker is on top, keeping marker; returns empty if absent." );

		SBCatalog.Pure( 9, "waitlist.join", "row:string value:scalar", "string", "Append scalar text to the back only if not already present, preserving existing queue order." );
		SBCatalog.Pure( 9, "waitlist.leave", "row:string value:string", "string", "Remove the first exact occurrence of value from a waiting list, leaving absent entries unchanged." );
		SBCatalog.Pure( 9, "waitlist.position", "row:string value:string", "int", "One-based position of the first exact match from the front (1 is next), or 0 if absent." );
		SBCatalog.Pure( 9, "waitlist.prioritize", "row:string value:scalar", "string", "Place scalar text at the front of the waiting list, moving an existing entry or inserting a new one." );
		SBCatalog.Pure( 9, "waitlist.bump", "row:string value:string steps:int", "string", "Shift an existing entry forward (positive) or back (negative) by steps, clamped to valid slots." );
		SBCatalog.Pure( 9, "waitlist.next_after", "row:string current:string", "string", "Return the item after current wrapping around to the front, or the front item if current is absent." );
		SBCatalog.Pure( 9, "waitlist.prev_before", "row:string current:string", "string", "Return the item before current wrapping around to the back, or the back item if current is absent." );
		SBCatalog.Pure( 9, "waitlist.ready_batch", "row:string ready:string count:int", "string", "Take up to count nonnegative items from a waiting list that also appear in ready, in queue order." );
		SBCatalog.Pure( 9, "waitlist.defer_unready", "row:string ready:string", "string", "Stable-partition a waiting list so entries present in ready precede entries absent from ready." );
		SBCatalog.Pure( 9, "waitlist.deal", "row:string groups:int group:int", "string", "Deal items round-robin across groups (1 to 32) and return zero-based group." );

		SBCatalog.Pure( 9, "pack.of", "a?:scalar b?:scalar c?:scalar d?:scalar", "string", "Pack zero to four scalars into a text.pack row in argument order." );
		SBCatalog.Pure( 9, "pack.repeat", "value:scalar count:int", "string", "Create a packed row repeating a scalar 0 to 32 times within 4096 UTF-16 units." );
		SBCatalog.Pure( 9, "pack.range", "start:int count:int step?:int", "string", "Generate 0 to 32 integer items starting at start with integer step (default 1)." );
		SBCatalog.Pure( 9, "pack.last_index", "row:string value:string", "int", "Last zero-based exact match in a packed row, or -1 if absent." );
		SBCatalog.Pure( 9, "pack.find_prefix", "row:string prefix:string ignore_case?:bool", "int", "First zero-based item starting with prefix (ordinal, case-sensitive by default), or -1 if absent." );
		SBCatalog.Pure( 9, "pack.remove_all", "row:string value:string", "string", "Remove every exact match of value from a packed row, preserving order of remaining items." );
		SBCatalog.Pure( 9, "pack.replace_all", "row:string find:string replacement:scalar", "string", "Replace every exact item equal to find with scalar text within 4096 UTF-16 units." );
		SBCatalog.Pure( 9, "pack.dedupe_runs", "row:string", "string", "Collapse consecutive equal items into one while keeping non-adjacent repeats." );
		SBCatalog.Pure( 9, "pack.frequencies", "row:string", "string", "Count occurrences of each distinct item in first-seen order as a JSON string dictionary." );
		SBCatalog.Pure( 9, "pack.mode", "row:string", "string", "Most frequent item in a packed row (ties keep earliest first appearance), or empty if empty." );
		SBCatalog.Pure( 9, "pack.same_bag", "left:string right:string", "bool", "True if two packed rows contain the same items with identical counts regardless of order." );
		SBCatalog.Pure( 9, "pack.sort_numbers", "row:string descending?:bool", "string", "Stable-sort a packed row of plain numbers numerically, ascending unless descending is true." );
		SBCatalog.Pure( 9, "pack.sort_by", "values:string keys:string numeric?:bool descending?:bool", "string", "Stable-sort packed values by equal-length packed keys using ordinal text or numeric order." );
		SBCatalog.Pure( 9, "pack.shuffle", "row:string seed:int", "string", "Deterministically shuffle a packed row using an integer seed." );
		SBCatalog.Pure( 9, "pack.weighted_pick", "items:string weights:string unit:number", "string", "Select one item from nonempty equal-length items and nonnegative weights using unit in [0,1)." );
	}
}
