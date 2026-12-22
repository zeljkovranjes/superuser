/// <summary>Run via picassoadmin.sh. Inputs are runtime snapshots, not a second copy of the module.</summary>
public sealed class SBPicassoScenario : SBHost
{
    SBProgram _program;
    List<string> _failures = new List<string>();
    List<Dictionary<string,string>> _pages = new List<Dictionary<string,string>>();
    List<string> _ids = new List<string>();
    Dictionary<string,SBAppearanceInfo> _looks = new Dictionary<string,SBAppearanceInfo>();
    List<SBValue> _sources = new List<SBValue>();
    List<List<SBValue>> _items = new List<List<SBValue>>();
    Dictionary<string,string> _metrics = new Dictionary<string,string>();
    string _rank = "player";
    string _reject = "";
    string _deniedPermission = "";
    string _operation;
    List<SBValue> _args;
    bool _more;
    bool _bypass;
    bool _writable = true;
    SBAppearanceRule _decision;

    public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
    {
        if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
        if ( name.StartsWith( "math." ) ) return SBMath.Call( name, args );
        if ( name.StartsWith( "settings." ) )
            foreach ( var setting in _program.Settings ) if ( "settings." + setting.Name == name ) return new SBValue( setting.Type, setting.Default );
        if ( name.StartsWith( "ledger." ) )
        {
            var page = _pages[(int)SuperuserArgumentParser.ReadInteger( args[0].Text )];
            if ( name == "ledger.count" ) return SBDataValue.Int( page.Count );
            var key = args[1].Text;
            if ( name == "ledger.key" ) return SBDataValue.Text( page.Keys.ToList()[(int)SuperuserArgumentParser.ReadInteger( key )] );
            if ( name == "ledger.get" ) return SBDataValue.Text( page.ContainsKey( key ) ? page[key] : "" );
            if ( !_writable ) return SBDataValue.Bool( false );
            if ( name == "ledger.remove" ) return SBDataValue.Bool( page.Remove( key ) );
            if ( name == "ledger.put" ) { page[key] = args[2].Text; return SBDataValue.Bool( true ); }
        }
        if ( name == "player.id" ) return SBDataValue.Text( args[0].Text );
        if ( name == "player.name" ) return SBDataValue.Text( args[0].Text == "42" ? "Staff" : "Player " + args[0].Text );
        if ( name == "player.rank" ) return SBDataValue.Text( _rank );
        if ( name == "people.count" ) return SBDataValue.Int( _ids.Count );
        if ( name == "people.at" ) return SBDataValue.At( _ids, args[0] );
        if ( name == "ranks.exists" ) return SBDataValue.Bool( args[0].Text == "player" || args[0].Text == "vip" );
        if ( name == "people.hasPerm" ) return SBDataValue.Bool( args[1].Text == "picassoadmin.bypass" ? _bypass : args[1].Text != _deniedPermission );
        if ( name == "appearance.get" ) return _looks[args[0].Text].Snapshot();
        if ( name == "appearance.sources" )
        {
            var rows = new SBValue( "sources", "" ) { Items = new List<SBValue>() };
            for ( var i = (int)SuperuserArgumentParser.ReadInteger( args[0].Text ); i < _sources.Count && rows.Items.Count < 32; i++ ) rows.Items.Add( _sources[i] );
            return rows;
        }
        if ( name == "appearance.count" ) return SBDataValue.Int( args[0].Items.Count );
        if ( name == "appearance.at" ) return args[0].Items[(int)SuperuserArgumentParser.ReadInteger( args[1].Text )];
        if ( name == "appearance.limit" ) _decision.Limit( args );
        else if ( name == "appearance.deny" ) _decision.Deny( args[0].Text );
        else if ( name.StartsWith( "appearance." ) ) { _operation = name; _args = args; }
        else if ( name == "command.reject" ) _reject = args[0].Text;
        else if ( name == "ui.item" ) _items.Add( args );
        else if ( name == "ui.more" ) _more = true;
        else if ( name == "ui.metric" )
        {
            var key = args[0].Text;
            var value = args[1].Text;
            if ( _metrics.ContainsKey( key ) ) value = (SuperuserArgumentParser.ReadInteger( _metrics[key] ) + SuperuserArgumentParser.ReadInteger( value )).ToString();
            _metrics[key] = value;
        }
        else throw new Exception( "Unexpected host request: " + name );
        return null;
    }

    void Expect( bool ok, string message ) { if ( !ok ) _failures.Add( message ); }

    void Event( string name, List<SBValue> args )
    {
        foreach ( var handler in _program.Events )
        {
            if ( handler.Name != name ) continue;
            var locals = new Dictionary<string,SBValue>();
            for ( var i = 0; i < handler.Args.Count; i++ ) locals.Add( handler.Args[i].Name, args[i] );
            SBVm.Run( handler, locals, this );
        }
    }

    bool Command( string name, string arguments )
    {
        var values = arguments == "" ? new string[0] : arguments.Split( '|' );
        _reject = "";
        _operation = "";
        foreach ( var handler in _program.Commands )
        {
            if ( handler.Name != name ) continue;
            var locals = new Dictionary<string,SBValue> { ["caller"] = new SBValue( "player", "42" ) };
            for ( var i = 0; i < values.Length; i++ ) locals[handler.Args[i].Name] = new SBValue( handler.Args[i].Type, values[i] );
            SBVm.Run( handler, locals, this );
            if ( _reject == "" )
            {
                if ( _operation == "appearance.revalidate" ) Expect( handler.Perm == "picassoadmin.rules", "Unprotected policy edit: " + name );
                else Expect( handler.Immunity && _args[0].Text == values[0], "Session target changed: " + name );
            }
            else Expect( _operation == "", "A rejected edit staged an operation: " + name );
            return _reject == "";
        }
        throw new Exception( "Missing command " + name );
    }

    void Change( string name, string args )
    {
        Expect( Command( name, args ) && _operation == "appearance.revalidate", name + " failed or didn't recheck online players: " + _reject );
    }

    string Review( string id )
    {
        _decision = new SBAppearanceRule { Subject = id };
        Event( "appearance.applying", new List<SBValue> { new SBValue( "player", id ), _looks[id].Snapshot() } );
        return _decision.Reason;
    }

    void Query( string key )
    {
        _items.Clear();
        _metrics.Clear();
        for ( var start = 0; start < 128; start += 8 )
        {
            _more = false;
            Event( "ui.query", new List<SBValue> { new SBValue( "player", "42" ), SBDataValue.Text( key ), SBDataValue.Int( start ) } );
            if ( !_more ) return;
        }
        throw new Exception( "Unterminated table " + key );
    }

    void Load( Dictionary<string,string> files )
    {
        var result = SBCompiler.Project( files );
        foreach ( var problem in result.Diagnostics ) _failures.Add( problem.File + ":" + problem.Line + ":" + problem.Column + " " + problem.Message );
        _program = result.Program;
        if ( _program is not null ) Event( "start", new List<SBValue>() );
    }

    public List<string> Check( Dictionary<string,string> files )
    {
        for ( var i = 0; i < 3; i++ ) _pages.Add( new Dictionary<string,string>() );
        Load( files );
        if ( _program is null ) return _failures;
        var features = new List<string>();
        var pins = new List<string>();
        Expect( SBRequirements.Problem( _program, features, pins, false ).Contains( "chomnr.picasso" ), "Missing addon was accepted." );
        features.Add( "addon:chomnr.picasso" );
        Expect( SBRequirements.Problem( _program, features, pins, false ) != "", "An inactive provider was accepted." );
        features.Add( "appearance:chomnr.picasso" );
        Expect( SBRequirements.Problem( _program, features, pins, false ) == "", "The enabled addon and provider were rejected." );
        Query( "summary" );
        Expect( _metrics["Online"] == "0" && _metrics["Mounted"] == "0" && _metrics["Blocked"] == "0", "Empty server summary was incorrect." );
        var page = SBViewWire.Tree( _program, new Dictionary<string,string>() )[0];
        Expect( page.Title == "Model Moderation" && page.Children[1].Children.Count == 3, "Incorrect moderation view tree." );
        for ( var i = 1; i <= 11; i++ )
        {
            var id = i.ToString();
            _ids.Add( id );
            _looks[id] = new SBAppearanceInfo { ModelName = "Default", SourceType = "default" };
        }
        _looks["1"] = new SBAppearanceInfo { ModelPath = "mount://hl2/models/alyx.vmdl", ModelName = "Alyx", SourceType = "mount", SourceId = "hl2", SourceName = "Half-Life 2", Scale = 1.2f, Opacity = 0.5f, Effects = 7 };
        _looks["2"] = new SBAppearanceInfo { ModelPath = "models/tri/a.vmdl", ModelName = "Figure", SourceType = "workshop", SourceId = "sample.pack", SourceName = "Sample Pack" };
        _looks["3"] = new SBAppearanceInfo { ModelPath = "models/tri/b.vmdl", ModelName = "Local Figure", SourceType = "local", SourceId = "local", Thumbnail = "models/tri/b.png" };
        _sources.Add( _looks["4"].Source( 8 ) );
        _sources.Add( _looks["3"].Source( 1 ) );
        _sources.Add( _looks["1"].Source( 1 ) );
        _sources.Add( _looks["2"].Source( 1 ) );
        for ( var i = 0; i < 9; i++ ) _sources.Add( new SBAppearanceInfo { SourceType = "mount", SourceId = "game" + i }.Source( 0 ) );
        Query( "live" );
        Expect( _items.Count == 11 && _items[0][3].Text == "Mount: Half-Life 2" && _items[1][3].Text == "Workshop: sample.pack" && _items[2][3].Text == "Local" && _items[3][3].Text == "Default", "Live origins or pagination incorrect." );
        Expect( _items[0][1].Text.Contains( "Alyx" ) && _items[0][2].Text == _looks["1"].ModelPath && _items[0][5].Text.Contains( "50%" ) && _items[0][8].Text.Contains( "Blacklist Model" ), "Missing live model, copy path, opacity or action." );
        Expect( _items[2][7].Text == _looks["3"].Thumbnail && !_items[3][8].Text.Contains( "Blacklist Model" ), "Lost the thumbnail or offered to block the default body." );
        Query( "sources" );
        Expect( _items.Count == 11 && _items[0][5].Text.Contains( "1 online" ) && _items[10][5].Text.Contains( "0 online" ), "Source usage or unused mounts missing." );
        Expect( Review( "1" ) == "" && _decision.Effects == 4 && _decision.Opacity == 1, "Default caps or blacklist failed." );
        Expect( !Command( "whitelist", "" ) && Review( "1" ) == "", "Whitelist activated without confirmation." );
        Change( "whitelist", "true" );
        Expect( Review( "1" ) != "" && Review( "4" ) == "", "Empty whitelist failed or blocked default." );
        Query( "live" );
        Expect( _items[0][8].Text.Contains( "Allow Model" ), "Whitelist action did not switch." );
        Change( "allowmodel", "1" );
        Change( "alloworigin", "2" );
        Expect( Review( "1" ) == "" && Review( "2" ) == "" && Review( "3" ) != "", "Model and package approvals leaked or failed." );
        Change( "blocksource", "mount:hl2" );
        Expect( Review( "1" ) != "", "A mount block lost to model approval." );
        Change( "rankonly", "mount:hl2|vip" );
        Query( "sources" );
        Expect( _items[0][3].Text == "Rank-Only: vip", "The source control did not reflect its rank restriction." );
        Expect( Review( "1" ) != "", "Rank-only allowed a guest." );
        _rank = "vip";
        Expect( Review( "1" ) == "", "Rank-only rejected the approved rank." );
        _rank = "player";
        Change( "allowsource", "mount:hl2" );
        Change( "blockorigin", "2" );
        Change( "addrule", "MODELS\\TRI\\*|allow|model|player|Permitted" );
        Expect( Review( "1" ) == "" && Review( "2" ) != "" && Review( "3" ) == "", "Wildcard, package block or source replacement failed." );
        Change( "fromplayer", "3|block|model|player|Reason: a,b;c" );
        Expect( Review( "3" ) == "Reason: a,b;c", "Scoped denial reason not preserved." );
        _bypass = true;
        Expect( Review( "3" ) != "", "Staff bypass enabled without the switch." );
        Change( "bypass", "" );
        Load( files );
        Expect( Review( "3" ) == "", "Bypass did not survive reload." );
        _bypass = false;
        Expect( Review( "3" ) != "" && Review( "2" ) != "", "Rules were lost on reload or bypass leaked to a guest." );
        Query( "summary" );
        Expect( _metrics["Online"] == "11" && _metrics["Mounted"] == "10" && _metrics["Blocked"] == "2" && _metrics["Mode"] == "Whitelist Mode", "Summary counts or mode incorrect." );
        Change( "blacklist", "" );
        _rank = "vip";
        Expect( Review( "3" ) == "", "Rank scope leaked to another rank." );
        _rank = "player";
        Query( "rules" );
        Expect( _items[3][5].Text.Contains( "Reason: a,b;c" ) && _items[3][2].Text.Contains( "Staff" ), "Rule reason or actor missing from the table." );
        var first = _items[0][0].Text;
        var last = _items[_items.Count - 1][0].Text;
        Change( "blockmodel", "1" );
        Expect( !Command( "remove", first ) && Review( "1" ) != "", "Stale selection deleted a replacement." );
        Query( "rules" );
        Change( "remove", _items[0][0].Text + "," + last );
        Expect( Review( "1" ) == "" && _pages[1].Count == 0, "Bulk removal failed across pages." );
        Change( "rankpreset", "vip|Original" );
        _rank = "vip";
        Expect( Review( "1" ) != "" && _decision.Effects == 0, "Original rank preset not enforced." );
        Change( "rankpreset", "vip|Creative" );
        Expect( Review( "1" ) == "" && _decision.Scale == 1.6f && _decision.Effects == 9, "Creative preset not applied." );
        _deniedPermission = "picassoadmin.effects";
        Expect( Review( "1" ) == "" && _decision.Effects == 0, "Effects permission bypassed by preset." );
        _deniedPermission = "picassoadmin.mounts";
        Expect( Review( "1" ) != "", "Mount permission not enforced." );
        _deniedPermission = "picassoadmin.models";
        Expect( Review( "3" ) != "" && Review( "4" ) == "", "Model permission failed or disabled the safe default." );
        _deniedPermission = "picassoadmin.workshop";
        Expect( Review( "2" ).Contains( "Workshop" ), "Workshop permission was ignored." );
        _deniedPermission = "";
        Expect( !Command( "addrule", "models/*/bad.vmdl" ) && !Command( "rankonly", "mount:hl2|missing" ), "Malformed wildcard or unknown rank accepted." );
        _looks["5"] = new SBAppearanceInfo { SourceType = "local", ModelPath = "models/steam_bot.vmdl" };
        Change( "addrule", "/models/steam_bot.vmdl_c" );
        Expect( Review( "5" ) != "", "A compiled model path did not match its canonical form." );
        _looks["6"] = new SBAppearanceInfo { SourceType = "mount", SourceId = "hl2", ModelPath = "mount://hl2/models/head.mdl.vmdl" };
        Change( "addrule", "mount://hl2/models/head.mdl.animated.vmdl" );
        Expect( Review( "6" ) != "", "An animated mount alias did not match the underlying path." );
        _writable = false;
        Expect( !Command( "blockmodel", "1" ) && Review( "1" ) == "", "A failed save changed policy." );
        _writable = true;
        for ( var i = 1; i <= 10; i++ ) Change( "addrule", _looks["1"].ModelPath.Substring( 0, i ) + "*|allow" );
        Expect( Review( "1" ) == "", "A full prefix set failed the policy budget." );
        Expect( !Command( "addrule", "new/*" ), "An unbounded prefix scan was accepted." );
        Query( "rules" );
        Expect( _items.Count == _pages[0].Count + _pages[1].Count, "Rules were lost between UI pages." );
        Expect( Command( "setmodel", "2|mount://hl2/models/b.vmdl" ) && _operation == "appearance.apply" && _args[2].Text == "", "Missing source prevented mount inference." );
        Expect( Command( "setmodel", "2|models/c.vmdl|sample.pack" ) && _operation == "appearance.apply" && _args[2].Text == "sample.pack", "Wrong model change target or package." );
        Expect( Command( "resetmodel", "2" ) && _operation == "appearance.reset", "Reset failed." );
        Expect( Command( "stripeffects", "2" ) && _operation == "appearance.stripEffects", "Strip effects failed." );
        Expect( Command( "release", "2" ) && _operation == "appearance.release", "Release failed." );
        return _failures;
    }
}
