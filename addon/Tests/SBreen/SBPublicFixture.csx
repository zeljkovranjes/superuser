/// <summary>Q/A subjects shared by the transport benchmark and the private VM build. No player impersonation.</summary>
public sealed class SBPublicFixture
{
	public SBPublicRow[] Rows;
	public string[] Tickets;
	public HashSet<string> Visible = new HashSet<string>();
	readonly Dictionary<SBPublicView, int> _start = new Dictionary<SBPublicView, int>();

	public SBPublicFixture( int count )
	{
		Rows = new SBPublicRow[count];
		Tickets = new string[count];
		for ( int i = 0; i < count; i++ )
		{
			var ticket = Ticket( Id( i ) );
			Tickets[i] = ticket;
			Visible.Add( ticket );
			var row = new SBPublicRow();
			row.Set( "id", Id( i ) );
			row.Set( "name", "Guest " + (i + 1) );
			row.Set( "ink", "#9dd2ea" );
			row.Set( "role", "builder" );
			row.Set( "roles", "builder,player" );
			row.Set( "rank", "Builder" );
			row.Set( "prefix", "[B]" );
			row.Set( "prefixTitle", "[B]" );
			row.Number( SBPublicRow.Armor, 65 );
			Rows[i] = row;
		}
	}

	public static string Id( int i ) => (900000000 + i).ToString();
	public static string Ticket( string id ) => "00000000-0000-0000-0000-000" + id;

	public void Change( int tick, bool animate )
	{
		for ( int i = 0; i < Rows.Length; i++ )
		{
			var row = Rows[i];
			var step = tick + i;
			row.Number( SBPublicRow.Health, step % 101 );
			row.Number( SBPublicRow.Ammo, step % 31 );
			if ( !animate ) continue;
			row.Number( SBPublicRow.Armor, step % 76 );
			var odd = step % 2 == 1;
			row.Set( "name", (odd ? "Guest " : "Host ") + (i + 1) );
			row.Set( "role", odd ? "builder" : "guard" );
			row.Set( "roles", odd ? "builder,player" : "guard,player" );
			row.Set( "rank", odd ? "Builder" : "Guard" );
			row.Set( "prefix", odd ? "[B]" : "[G]" );
			row.Set( "prefixTitle", odd ? "[B]" : "[G]" );
		}
	}

	public bool Project( SBPublicView view )
	{
		var start = _start.ContainsKey( view ) ? _start[view] : 0;
		for ( int offset = 0; offset < Rows.Length; offset++ )
		{
			var i = (offset + start) % Rows.Length;
			if ( !view.Project( Tickets[i], Rows[i] ) ) { _start[view] = i; return false; }
		}
		_start.Remove( view );
		return true;
	}
}
