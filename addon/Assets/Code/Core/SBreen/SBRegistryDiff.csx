/// <summary>Plain text, not markup. Bound the edit matrix independently of author-controlled line counts.</summary>
public static class SBRegistryDiff
{
	public static string Compare( string before, string after )
	{
		if ( before == after ) return "";
		var old = before.Split( '\n' );
		var next = after.Split( '\n' );
		var first = 0;
		var a = old.Length;
		var b = next.Length;
		while ( first < a && first < b && old[first] == next[first] ) first++;
		while ( a > first && b > first && old[a - 1] == next[b - 1] ) { a--; b--; }
		var width = b - first + 1;
		var height = a - first + 1;
		int[] lengths = null;
		if ( width > 1 && height > 1 && width <= 65536 / height )
		{
			lengths = new int[width * height];
			for ( var i = a - 1; i >= first; i-- )
			{
				for ( var j = b - 1; j >= first; j-- )
				{
					var p = (i - first) * width + j - first;
					lengths[p] = old[i] == next[j] ? 1 + lengths[p + width + 1] : Math.Max( lengths[p + width], lengths[p + 1] );
				}
			}
		}
		var text = new StringBuilder();
		text.Append( "@@ -" + (first + 1) + "," + (a - first) + " +" + (first + 1) + "," + (b - first) + " @@\n" );
		var left = first;
		var right = first;
		// Large changes are one lossless replacement hunk, never a truncated or quadratic diff.
		while ( left < a || right < b )
		{
			var p = (left - first) * width + right - first;
			if ( left < a && right < b && old[left] == next[right] )
			{
				text.Append( "  " ).Append( old[left++] ).Append( "\n" );
				right++;
			}
			else if ( left < a && (right == b || lengths is null || lengths[p + width] >= lengths[p + 1]) )
				text.Append( "- " ).Append( old[left++] ).Append( "\n" );
			else text.Append( "+ " ).Append( next[right++] ).Append( "\n" );
		}
		return text.ToString();
	}
}
