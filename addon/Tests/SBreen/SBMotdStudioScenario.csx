/// <summary>Run with SBMotdStudio.sh. Observe document requests before client consent, network or rendering.</summary>
public sealed class SBMotdStudioScenario : SBHost
{
    List<string> _failures = new List<string>();
    Dictionary<string,SuperuserSettingDefinition> _definitions = new Dictionary<string,SuperuserSettingDefinition>();
    Dictionary<string,SBValue> _settings = new Dictionary<string,SBValue>();
    Dictionary<string,string> _ledger = new Dictionary<string,string>();
    SBBuffers _buffers = new SBBuffers();
    SBHandler _command;
    SBHandler _join;
    bool _replay;
    bool _allowed = true;
    bool _writable = true;
    bool _available = true;
    long _now = 172799;
    bool _shown;
    string _refusal;
    string _title;
    string _delay;
    string _tab;
    List<string> _pages = new List<string>();

    public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
    {
        if ( name.StartsWith( "settings." ) ) return _settings[name];
        if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
        if ( name.StartsWith( "buffer." ) ) return _buffers.Call( name, args, _now );
        if ( name == "server.now" ) return SBDataValue.Int( _now );
        if ( name == "server.rejoining" ) return SBDataValue.Bool( _replay );
        if ( name == "people.hasPerm" ) return SBDataValue.Bool( _allowed && args[1].Text == "motdstudio.view" );
        if ( name == "player.id" ) return SBDataValue.Text( SBDataValue.Handle( args[0] ) );
        if ( name == "ledger.get" || name == "ledger.put" )
        {
            var page = SuperuserArgumentParser.ReadInteger( args[0].Text );
            if ( page < 0 || page > 31 ) throw new Exception( "Invalid ledger page." );
            var key = args[0].Text + ":" + args[1].Text;
            if ( name == "ledger.get" ) return SBDataValue.Text( _ledger.ContainsKey( key ) ? _ledger[key] : "" );
            if ( _writable ) _ledger[key] = args[2].Text;
            return SBDataValue.Bool( _writable );
        }
        if ( name == "pages.begin" ) { _title = args[0].Text; _delay = args[1].Text; }
        else if ( name == "pages.tab" ) _tab = args[0].Text;
        else if ( name == "ui.html_view" || name == "ui.web_view" )
        {
            var web = name == "ui.web_view";
            var url = web ? args[0].Text : "";
            var body = args[web ? 1 : 0].Text;
            var format = args[web ? 2 : 1].Text;
            _pages.Add( _tab + "|" + url + "|" + format + "|" + body );
            _tab = "";
        }
        else if ( name == "pages.website" ) { if ( args[0].Text != "" ) _pages[_pages.Count - 1] += "|visit " + args[0].Text; }
        else if ( name == "pages.show" )
        {
            if ( _shown || _title == "" || _pages.Count < 1 || _pages.Count > SBPageBundle.MaximumTabs ) throw new Exception( "Invalid document request." );
            _shown = _available;
            return SBDataValue.Bool( _shown );
        }
        else if ( name == "command.reject" ) _refusal = args[0].Text;
        else throw new Exception( "Unexpected operation: " + name );
        return null;
    }

    void Expect( bool ok, string message ) { if ( !ok ) _failures.Add( message ); }

    void Set( string key, string value )
    {
        var definition = _definitions[key];
        var error = definition.Refusal( value );
        if ( error is not null ) throw new Exception( error );
        var kind = definition.Kind;
        if ( kind == "integer" ) kind = "int";
        if ( kind == "choice" || kind == "text" ) kind = "string";
        _settings["settings." + key] = new SBValue( kind, definition.Canonical( value ) );
    }

    bool Open( SBHandler handler, string id )
    {
        _shown = false;
        _refusal = "";
        _title = "";
        _delay = "";
        _tab = "";
        _pages.Clear();
        var locals = new Dictionary<string,SBValue>();
        locals[handler == _join ? handler.Args[0].Name : "caller"] = new SBValue( "player", id );
        SBVm.Run( handler, locals, this );
        return _shown;
    }

    void Content()
    {
        Set( "show_on_join", "true" );
        Set( "frequency", "EveryJoin" );
        Set( "title", "Player guide" );
        Set( "delay", "5" );
        Expect( _definitions["delay"].Refusal( "-1" ) is not null && _definitions["delay"].Refusal( "6" ) is not null, "Read delay escaped the 0 to 5 second range." );
        Set( "mode", "Local" );
        Set( "source", "Website" );
        Set( "label", "News" );
        Set( "url", "https://news.example.com/read" );
        Set( "format", "markdown" );
        Set( "body", "# News\n\n[Details](https://news.example.com/read)" );
        Expect( Open( _command, "42" ) && _pages.Count == 1 && _pages[0] == "||markdown|# News\n\n[Details](https://news.example.com/read)"
            && _title == "Player guide" && _delay == "5", "Local command lost Markdown, used a dormant website or ignored the read timer." );
        Set( "mode", "Website" );
        Set( "source", "Local" );
        Set( "format", "html" );
        Set( "body", "<h1>Offline news</h1>" );
        Set( "delay", "0" );
        Expect( Open( _join, "42" ) && _pages.Count == 1 && _pages[0] == "|https://news.example.com/read|html|<h1>Offline news</h1>" && _delay == "0", "Website join omitted its local HTML fallback or forced a delay." );
        Set( "mode", "Tabbed" );
        Set( "label2", "Rules" ); Set( "source2", "Website" ); Set( "url2", "https://rules.example.com/" );
        Set( "format2", "markdown" ); Set( "body2", "**Play fair**" );
        Set( "label3", "Meetups" ); Set( "source3", "Local" ); Set( "format3", "markdown" ); Set( "body3", "Tonight" );
        Set( "label4", "Support" ); Set( "source4", "Website" ); Set( "url4", "https://help.example.com/" );
        Set( "format4", "html" ); Set( "body4", "<p>Ask staff</p>" );
        var expected = new List<string> { "News||html|<h1>Offline news</h1>", "Rules|https://rules.example.com/|markdown|**Play fair**", "Meetups||markdown|Tonight", "Support|https://help.example.com/|html|<p>Ask staff</p>" };
        Set( "label5", "Visit" ); Set( "source5", "Local" ); Set( "format5", "markdown" ); Set( "body5", "Join us" );
        expected.Add( "Visit||markdown|Join us" );
        foreach ( var count in new List<int> { 5, 4, 2, 3 } )
        {
            Set( "tabs", count.ToString() );
            foreach ( var handler in new List<SBHandler> { _command, _join } )
            {
                Expect( Open( handler, "42" ) && _pages.Count == count, handler.Name + " ignored tab count " + count );
                for ( int i = 0; i < count && i < _pages.Count; i++ ) Expect( _pages[i] == expected[i], handler.Name + " mixed up page " + (i + 1) );
            }
        }
        Set( "reader_order", "52143" );
        Expect( Open( _command, "42" ) && _pages[0] == expected[4] && _pages[2] == expected[0], "Moving a page discarded its contents or fallback." );
        Set( "reader_order", "12345" );
        Set( "source", "Website" );
        Expect( Open( _command, "42" ) && _pages[0] == "News|https://news.example.com/read|html|<h1>Offline news</h1>", "The first tab could not switch to a website." );
        Set( "website", "https://example.com/" );
        Set( "website3", "https://discord.gg/abc" );
        foreach ( var handler in new List<SBHandler> { _command, _join } )
            Expect( Open( handler, "42" ) && _pages[0] == "News|https://news.example.com/read|html|<h1>Offline news</h1>|visit https://example.com/"
                && _pages[1] == expected[1] && _pages[2] == expected[2] + "|visit https://discord.gg/abc", handler.Name + " put a website button on the wrong page." );
        Set( "website", "" );
        Set( "website3", "" );
        _available = false;
        Expect( !Open( _command, "42" ) && _refusal != "", "Failed command did not explain that the page could not open." );
        _available = true;
    }

    void Triggers()
    {
        Set( "mode", "Local" );
        Set( "frequency", "Session" );
        Set( "show_on_join", "false" );
        Expect( !Open( _join, "42" ) && Open( _command, "42" ), "Turning off automatic display also blocked !motd or still displayed on join." );
        Set( "show_on_join", "true" );
        _replay = true;
        Expect( !Open( _join, "42" ), "Module reload displayed a synthetic join." );
        _replay = false;
        _allowed = false;
        Expect( !Open( _join, "42" ), "Join bypassed revoked player access." );
        _allowed = true;
        _available = false;
        Open( _join, "42" );
        _available = true;
        Expect( Open( _join, "42" ) && !Open( _join, "42" ) && Open( _join, "43" ) && Open( _command, "42" ), "Session cooldown counted manual/failed opens, leaked across players or blocked !motd." );
        Set( "reader_revision", "1" );
        Expect( Open( _join, "42" ) && !Open( _join, "42" ), "A new revision must override the session dismissal exactly once." );
        _buffers = new SBBuffers();
        Expect( Open( _join, "42" ), "Session cooldown survived a fresh server session." );
        Set( "frequency", "Daily" );
        _available = false;
        Open( _join, "42" );
        _available = true;
        Expect( Open( _command, "42" ) && Open( _join, "42" ) && !Open( _join, "42" ) && Open( _join, "43" ), "Daily cooldown was not per-player and per-successful join." );
        _buffers = new SBBuffers();
        Expect( !Open( _join, "42" ) && Open( _command, "42" ), "Daily cooldown did not persist across sessions or blocked !motd." );
        Set( "reader_revision", "2" );
        Expect( Open( _join, "42" ) && !Open( _join, "42" ), "A new revision must override the daily dismissal exactly once." );
        _now++;
        Expect( Open( _join, "42" ) && !Open( _join, "42" ), "Daily cooldown did not reset at midnight UTC." );
        _writable = false;
        Expect( Open( _join, "44" ) && !Open( _join, "44" ), "A refused ledger write caused repeated displays in the same session." );
        _now += 86400;
        Expect( Open( _join, "44" ), "Volatile fallback incorrectly blocked the next UTC day." );
    }

    public List<string> Check( Dictionary<string,string> files )
    {
        var result = SBCompiler.Project( files );
        foreach ( var issue in result.Diagnostics ) _failures.Add( issue.File + ":" + issue.Line + ":" + issue.Column + " " + issue.Message );
        var program = result.Program;
        if ( program is null ) return _failures;
        foreach ( var setting in program.Settings )
        {
            _definitions[setting.Name] = setting.Definition( program.Id );
            Set( setting.Name, setting.Default );
        }
        foreach ( var command in program.Commands ) if ( command.Name == "motd" ) _command = command;
        foreach ( var handler in program.Events ) if ( handler.Name == "join" ) _join = handler;
        Expect( _command is not null && _command.QualifiedName == "motdstudio.motd" && _command.Args.Count == 0
            && _command.Perm == "motdstudio.view" && program.PermissionRanks[_command.Perm] == "player", "Ordinary players cannot invoke !motd without a target." );
        var editor = SBViewWire.Tree( program, new Dictionary<string,string>() )[0];
        Expect( editor.Arg( "perm", -1, "" ) == "motdstudio.edit" && program.PermissionRanks["motdstudio.edit"] == "admin", "The editor is not restricted to administrators." );
        Content();
        Triggers();
        var markup = new SBReaderMarkup();
        var document = SBHtmlDocument.Local( "<style>h1 {color:#123456;font-size:26px}</style><h1>Welcome</h1>", markup );
        Expect( document.Error == "" && document.Runs[0].Text == "Welcome" && markup.Styles["h1"]["color"] == "#123456", "Safe local typography was not parsed." );
        foreach ( var broken in new List<string> { "<h1>Unclosed", "<p></h2>", "<p title='broken>Title", "<style>p{position:absolute}</style><p>Text</p>", "<style>body{color:url(https://example.com/)}</style>Text", "<script>alert(1)</script>" } )
            Expect( SBReaderMarkup.Problem( broken ) != "", "Unsafe or malformed content did not report a problem: " + broken );
        Expect( SBReaderMarkup.Problem( "<p>Fixed.</p>" ) == "", "Corrected markup did not recover." );
        return _failures;
    }
}
