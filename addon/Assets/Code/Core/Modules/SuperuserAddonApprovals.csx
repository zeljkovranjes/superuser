/// <summary>
/// Which external addons an owner turned on, kept in a Superuser file of its own: the module switches would let an
/// addon inherit the decision made for an sBreen module that once had the same ID. An addon nobody decided about is off.
/// A decision counts only for the package and the permissions it was made for.
/// </summary>
public sealed class SuperuserAddonApprovals
{
	public const string FileModule = "superuser";
	public const string FileName = "addons";
	public const int Maximum = 256;

	Dictionary<string, SuperuserAddonApproval> _addons = new Dictionary<string, SuperuserAddonApproval>();

	public SuperuserAddonApproval Find( string id ) => id is not null && _addons.ContainsKey( id ) ? _addons[id] : null;

	public bool Allows( string id, string package, string permissions )
	{
		var saved = Find( id );
		return saved is not null && saved.Enabled && saved.Package == package && saved.Declared == permissions;
	}

	/// <summary>What changed since an owner turned the addon on, in plain words; "" when nothing did, or it isn't on.</summary>
	public string Changed( string id, string package, string permissions )
	{
		var saved = Find( id );
		if ( saved is null || !saved.Enabled ) return "";
		if ( saved.Package != package )
			return $"It now comes from {SuperuserAddonRules.PackageWords( package )} instead of {SuperuserAddonRules.PackageWords( saved.Package )}. An owner must turn it on again.";
		if ( saved.Declared == permissions ) return "";
		var before = SuperuserAddonRules.List( saved.Declared );
		var added = new List<string>();
		foreach ( var key in SuperuserAddonRules.List( permissions ) ) if ( !before.Contains( key ) ) added.Add( SuperuserAddonRules.Words( key ) );
		return (added.Count == 0 ? "It asks for fewer permissions than before." : "It now also asks for " + string.Join( ", ", added ) + ".") + " An owner must turn it on again.";
	}

	/// <summary>A copy with this decision in it, so a failed save leaves the old one in force. Throws when it is full.</summary>
	public SuperuserAddonApprovals With( string id, bool enabled, string package, string permissions )
	{
		if ( !SuperuserKey.IsValid( id ) ) throw new Exception( $"Addon ID '{id}' must be a lowercase key." );
		var next = Read( Write() );
		if ( !next._addons.ContainsKey( id ) && next._addons.Count >= Maximum ) throw new Exception( $"At most {Maximum} Steam Workshop addons." );
		next._addons[id] = new SuperuserAddonApproval { Id = id, Enabled = enabled, Package = package ?? "", Declared = permissions ?? "" };
		return next;
	}

	public string Write()
	{
		var ids = _addons.Keys.ToList();
		ids.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		var rows = new JsonArray();
		foreach ( var id in ids )
		{
			var row = new JsonObject();
			row["id"] = JsonValue.Create( id );
			row["enabled"] = JsonValue.Create( _addons[id].Enabled );
			row["package"] = JsonValue.Create( _addons[id].Package );
			row["permissions"] = JsonValue.Create( _addons[id].Declared );
			rows.Add( row );
		}
		var root = new JsonObject();
		root["addons"] = rows;
		return root.ToJsonString();
	}

	/// <summary>Reads the file (null for none). Throws naming what is wrong: a file that can't be read approves nothing.</summary>
	public static SuperuserAddonApprovals Read( string text )
	{
		var approvals = new SuperuserAddonApprovals();
		if ( text is null ) return approvals;
		var rows = SuperuserJson.Array( SuperuserJson.Parse( text ), "addons", Maximum, FileName );
		for ( int i = 0; i < rows.Count; i++ )
		{
			var row = SuperuserJson.Item( rows, i, FileName );
			var addon = new SuperuserAddonApproval();
			addon.Id = SuperuserJson.Text( row, "id", SuperuserKey.MaximumLength, FileName );
			addon.Enabled = row["enabled"].GetValue<bool>();
			addon.Package = SuperuserJson.Text( row, "package", 20, FileName );
			addon.Declared = SuperuserJson.Text( row, "permissions", SuperuserAddonRules.MaximumPermissionsLength, FileName );
			if ( !SuperuserKey.IsValid( addon.Id ) || approvals._addons.ContainsKey( addon.Id ) ) throw new Exception( FileName + ": addon " + (i + 1) + " has a malformed or repeated ID." );
			approvals._addons.Add( addon.Id, addon );
		}
		return approvals;
	}
}
