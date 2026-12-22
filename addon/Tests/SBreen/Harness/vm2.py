import hashlib
import json
from pathlib import Path
import re
import shlex
import shutil
import subprocess
import tempfile
import time

HERE = Path(__file__).resolve().parent
CONTROL = HERE.parents[2] / 'dev/sbreen-vm2.sh'
SSH = ['ssh', '-o', 'BatchMode=yes', '-o', 'ConnectTimeout=10', 'vm2']


def remote(*args):
    with CONTROL.open('rb') as script:
        return subprocess.check_output(SSH + [shlex.join(['bash', '-s', '--', *args])], stdin=script, text=True, timeout=600).strip()


def instrument(src, relative):
    # Observe dispatch, not syntax, in a private copy of the exact build. A skipped
    # branch, compiled-but-unfired event, or entry present only in help never hits.
    if relative.name == 'SBSubscription.csx' and (HERE / 'SBVersionScenario.csx.in').exists():
        # Only the reserved QA pair can receive the deterministic outage/partial-history replies.
        request = 'SBRegistryHost.Request( "registry." + action, query.ToJsonString(), _actor, receive );'
        return src.replace(request, 'if ( Automatic && (_id == "versionbank" || _id == "versionreader") ) { SBVersionScenario.Reply( _old, action, _input, receive ); return; }\n\t\t' + request)
    if relative.name == 'SuperuserModules.csx' and (HERE / 'SBVersionScenario.csx.in').exists():
        return src.replace('void ResumeAddons( SuperuserHostState state, SuperuserHost host )',
                           'public void ResumeAddons( SuperuserHostState state, SuperuserHost host )')
    if relative.name == 'SBRegistry.csx':
        # A disposable drawer can render real feed replies without opening the network catalog.
        return src.replace('SBRegistryEntry Listing { get; private set; }', 'SBRegistryEntry Listing { get; set; }')
    if relative.name == 'SBMenuService.csx':
        return src.replace('Dictionary<Guid, SBMenuPeer> _peers =', 'public Dictionary<Guid, SBMenuPeer> _peers =').replace(
            'void Refresh( SuperuserHostState state )', 'public void Refresh( SuperuserHostState state )')
    if relative.name == 'SBMenuOffer.csx':
        return src.replace('var entry = Script.Program.GameEntries[slot];',
                           'var entry = Script.Program.GameEntries[slot]; SBCaseTrace.Hit( entry.Kind );')
    if relative.name == 'SBContacts.csx':
        return src.replace('void Dispatch( SBContactScope scope )', 'public void Dispatch( SBContactScope scope )')
    if relative.name == 'SBGuiClient.csx' and (HERE / 'SBGuiSecurityScenario.csx.in').exists():
        # Drive the native chat action during the actual player input stage, only for case 4.
        point = 'var score = Input.Down( "Score" );'
        return src.replace(point, 'SBGuiSecurityScenario.PressChat( this ); ' + point)
    if relative.name == 'SBVm.csx':
        return src.replace('Block( handler.Body, 1 );', 'Block( handler.Body, 1 ); SBCaseTrace.Hit( handler.Name );')
    if relative.name == 'SBPage.csx':
        src = src.replace('SBContent.Refresh( this, _values );\n\t\tif ( _preview ||',
                          'SBContent.Refresh( this, _values );\n\t\tSBCaseTrace.Hit( source.Kind );\n\t\tif ( _preview ||')
        src = src.replace('RuleLists( parent, group.Children, start, i );',
                          'RuleLists( parent, group.Children, start, i ); SBCaseTrace.Hit( child.Kind );')
        return src.replace('void Render( Sandbox.UI.Panel parent, SBViewWire node )\n\t{', '''void Render( Sandbox.UI.Panel parent, SBViewWire node )
    {
        var beforeCount = parent.ChildrenCount;
        RenderObserved( parent, node );
        if ( parent.ChildrenCount > beforeCount ) SBCaseTrace.Hit( node.Kind );
    }
    void RenderObserved( Sandbox.UI.Panel parent, SBViewWire node )
    {''')
    if relative.name == 'SBViewWire.csx':
        return src.replace('if ( stack.Count > 0 ) stack.RemoveAt( stack.Count - 1 );',
                           'if ( stack.Count > 0 ) { stack.RemoveAt( stack.Count - 1 ); SBCaseTrace.Hit( spec.Kind ); }')
    return re.sub(r'(public override SBValue Call\( string name, List<SBValue> args, Dictionary<string, SBValue> named \)\s*\{)',
                  r'\1\n\t\tSBCaseTrace.Hit( name );', src)


class Session:
    def __init__(self, path):
        if not re.fullmatch(r'/home/zeljko/su-dedicated\.[a-zA-Z0-9]{8}', path):
            raise ValueError('Not an isolated sBreen session')
        self.path = path

    def start(self, root, revision):
        # Exclude generated scenes and bundled modules, never rsync into hardlinked clients.
        assets = root / 'Assets'
        target = self.path + '/server/addons/sandbox/Assets/'
        remote('stop', self.path)
        # Sync only the isolated addon script tree with deletion. A rename across
        # release snapshots must not leave two declarations behind in the server.
        subprocess.run(['rsync', '-az', '--delete', '--include=*/', '--include=*.csx', '--exclude=*',
                        str(assets / 'Code') + '/', 'vm2:' + target + 'Code/'], check=True)
        subprocess.run(['rsync', '-az', '--exclude=/scenes', '--exclude=/Modules', str(assets) + '/', 'vm2:' + target], check=True)
        with tempfile.TemporaryDirectory() as d:
            stage = Path(d)
            for file in (assets / 'Code').rglob('S*.csx'):
                if not file.name.startswith('SB') and file.name != 'SuperuserModules.csx':
                    continue
                rel = file.relative_to(assets)
                raw = file.read_text()
                text = instrument(raw, rel)
                if text != raw:
                    (stage / rel).parent.mkdir(parents=True, exist_ok=True)
                    (stage / rel).write_text(text)
            for source, data in fixtures(root):
                (stage / source).write_bytes(data)
            subprocess.run(['rsync', '-az', str(stage) + '/', 'vm2:' + target], check=True)
        remote('start', self.path)
        subprocess.run(SSH + [f'echo {revision} > {self.path}/build-id'], check=True)

    def check(self, revision):
        if subprocess.check_output(SSH + ['cat ' + self.path + '/build-id'], text=True).strip() != revision:
            raise ValueError('VM2 session has a different build. Use --refresh to restart that session.')
        for app in ('server', 'client1', 'client2'):
            remote('call', self.path, app, 'instance_status')

    def call(self, app, code):
        return json.loads(remote('call', self.path, app, 'run_csharp', json.dumps({'code': code})))

    def aim(self):
        for n, pitch in enumerate((80, 80), 1):
            self.call(f'client{n}', f'''var player=Game.ActiveScene.GetAllComponents<PlayerController>().First(c=>!c.IsProxy);
if (player.Network.Owner.SteamId.ToString()!="9007199684237721{6+n}") throw new Exception("Unexpected client");
player.EyeAngles=new Angles({pitch},0,0);return new {{ pitch=player.EyeAngles.pitch }};''')

    def menu_guards(self, rows):
        # The server sees a proxy: only the owning client can move the guest.
        # Stand clear of the prop rays and wait for the real server hitboxes.
        players = '''var players=Game.ActiveScene.GetAllComponents<PlayerController>();
var guest=players.Single(c=>c.Network.Owner.SteamId.ToString()=="90071996842377218");
var owner=players.Single(c=>c.Network.Owner.SteamId.ToString()=="90071996842377217");'''
        client = players + '''
if (Networking.IsHost || guest.IsProxy || !owner.IsProxy) throw new Exception("Unexpected guest client");
var rot=Rotation.FromYaw(owner.EyeAngles.yaw);
var old=guest.WorldPosition;
guest.WorldPosition=%s;
guest.Transform.ClearInterpolation();
var pos=guest.WorldPosition;
return new { prev=new[]{old.x,old.y,old.z}, current=new[]{pos.x,pos.y,pos.z} };'''

        def synced(position):
            target = 'new Vector3(' + ','.join(f'{float(n)}f' for n in position) + ')'
            deadline = time.monotonic() + 5
            while True:
                reply = self.call('server', players + f'''
return new {{ distance=(guest.WorldPosition-{target}).Length }};''')
                if reply['distance'] < 2:
                    return
                if time.monotonic() >= deadline:
                    raise RuntimeError(f'Guest move did not replicate: {reply}')
                time.sleep(0.1)

        move = self.call('client2', client % 'owner.WorldPosition+rot.Forward*110f-rot.Right*86f')
        try:
            synced(move['current'])
            return self.batch('server', rows)
        finally:
            origin = 'new Vector3(' + ','.join(f'{float(n)}f' for n in move['prev']) + ')'
            restored = self.call('client2', client % origin)
            synced(restored['current'])

    def capture(self, filename):
        with CONTROL.open('rb') as script, filename.open('wb') as image:
            subprocess.run(SSH + [f'bash -s -- capture {self.path} client1'],
                           stdin=script, stdout=image, timeout=20, check=True)

    def tutorial_images(self, folder, manifest, items):
        surfaces = json.loads(manifest.read_text())
        folder.mkdir(exist_ok=True, parents=True)
        code = '''var t=Game.ActiveScene.GetAllComponents<Component>().Select(x=>x.GetType().Assembly)
            .Distinct().Select(a=>a.GetType("SBCaseTutorial")).First(t=>t!=null);'''
        results = {}
        try:
            for item in items:
                if item['area'] != 'tutorials':
                    continue
                slug = Path(item['src']).parent.name
                if slug not in surfaces:
                    continue
                args = json.dumps(item['body']) + ',' + json.dumps(surfaces[slug] or '')
                show = code + 'return new { text=t.GetMethod("Show").Invoke(null,new object[]{' + args + '}) };'
                deadline = time.monotonic() + 8
                while True:
                    text = self.call('client1', show)['text']
                    if text != 'pending' or time.monotonic() >= deadline:
                        break
                    time.sleep(0.2)
                if item['expect'] not in text:
                    results[slug] = 'Missing ' + item['expect'] + ': ' + text[:300]
                    continue
                self.capture(folder / (slug + '.png'))
                results[slug] = 'pass'
        finally:
            self.call('client1', code + 't.GetMethod("Close").Invoke(null,null);return new { closed=true };')
            (folder / 'results.json').write_text(json.dumps(results, indent=2))
        return set(surfaces) == set(results) and all(result == 'pass' for result in results.values())

    def screenshots(self, root, out, names):
        directory = out / 'screenshots'
        directory.mkdir(exist_ok=True, parents=True)
        rows = []
        available = {'SBStudioPickerScenario': 7, 'SBRegistryScenario': 8, 'SBPanelKitScenario': 6, 'SBGuiSecurityScenario': 5}
        panelkit = (root / 'Tests/SBreen/PanelKit/main.sbreen').read_text() if 'SBPanelKitScenario' in names else None
        self.batch('server', [{'mode': 'studio'}])
        try:
            for scenario in names:
                if scenario not in available:
                    raise ValueError('Invalid screenshot scenario: ' + scenario)
                prefix = '''var t=Game.ActiveScene.GetAllComponents<Component>().Select(x=>x.GetType().Assembly)
                    .Distinct().Select(a=>a.GetType("%s")).First(t=>t!=null);''' % scenario
                try:
                    for index in range(available[scenario]):
                        args = str(index)
                        if scenario == 'SBPanelKitScenario':
                            args += ',' + json.dumps(panelkit)
                        if scenario == 'SBGuiSecurityScenario':
                            args += ',' + json.dumps((root / 'Fixtures/gui_chat.sbreen').read_text() if index == 4 else '')
                        deadline = time.monotonic() + 45
                        code = prefix + 'return new { result=t.GetMethod("Run").Invoke(null,new object[]{' + args + '}) };'
                        while True:
                            answer = self.call('client1', code)['result']
                            if answer != 'pending' or time.monotonic() >= deadline:
                                break
                            time.sleep(0.2)
                        record = dict(scenario=scenario, index=index, actual=answer)
                        if answer == 'pass':
                            filename = directory / f'{scenario}-{index}.png'
                            self.capture(filename)
                            record['image'] = str(filename)
                        rows.append(record)
                        print(record, flush=True)
                finally:
                    self.call('client1', prefix + 't.GetMethod("Close").Invoke(null,null); return new { closed=true };')
        finally:
            self.batch('server', [{'mode': 'finish'}])
            (directory / 'results.json').write_text(json.dumps(rows, indent=2))
        return rows

    def batch(self, app, rows):
        # No script-generated value is evaluated as C# or used to form a shell command.
        payload = json.dumps(rows, separators=(',', ':'))
        server = 'true' if app == 'server' else 'false'
        code = '''var testServer = %s;
if (Connection.Local?.IsDedicatedServer != testServer || Networking.IsHost != testServer || !Networking.IsActive ||
    !new[]{"90071996842377217","90071996842377218"}.All(id=>Connection.All.Any(p=>p.SteamId.ToString()==id)) ||
    Connection.All.Any(p=>!p.SteamId.ToString().StartsWith("90071996842377"))) throw new Exception("Not the isolated two-client test");
var bridge = Game.ActiveScene.GetAllComponents<Component>().Select(x=>x.GetType().Assembly).Distinct()
    .Select(a=>a.GetType("SBCaseBridge")).First(t=>t!=null);
var reply = (string)bridge.GetMethod("Batch").Invoke(null,new object[]{%s,testServer});
return new { rows = reply };''' % (server, json.dumps(payload))
        reply = self.call(app, code)
        results = json.loads(reply['rows'])
        if len(results) != len(rows):
            raise RuntimeError('Incomplete engine reply')
        return results


def fixtures(root):
    yield 'SBCaseTrace.csx', (HERE / 'SBCaseTrace.csx').read_bytes()
    has_gui = (root / 'Assets/Code/Engine/SBreen/SBGuiApp.csx').exists()
    pattern = '*.csx.in' if has_gui else 'SBCase*.csx.in'
    for path in sorted(HERE.glob(pattern)):
        data = path.read_bytes()
        if not has_gui or not (HERE / 'SBMenuCase.csx.in').exists():
            data = b''.join(line for line in data.splitlines(keepends=True) if b'SBMenuCase.' not in line)
        if not has_gui or not (HERE / 'SBTagCase.csx.in').exists():
            data = b''.join(line for line in data.splitlines(keepends=True) if b'SBTagCase.' not in line)
        if not has_gui or not (HERE / 'SBVersionScenario.csx.in').exists():
            data = b''.join(line for line in data.splitlines(keepends=True) if b'SBVersionScenario.Run(' not in line)
        if not has_gui:
            if path.name == 'SBCaseTutorial.csx.in':
                continue
            data = b''.join(line for line in data.splitlines(keepends=True) if b'SBCaseTutorial.Render(' not in line)
            # The historical corpus is also run on its own pre-platform runtime.
            data = data.replace(b'scripts.Remove( host.State, host, id, scripts.Projects[id].Hash );',
                                b'scripts.Commit( host.State, host, id, scripts.Projects[id].Hash, null );')
            data = data.replace(b'if ( previous == next.Hash ) Remove( host, id );',
                                b'if ( previous == next.Hash ) { Remove( host, id ); previous = ""; }')
            data = data.replace(b'scripts.CommitSet( host.State, host, new List<SBProject> { next } );',
                                b'scripts.Commit( host.State, host, id, previous, next );')
        yield path.stem, data


def build_id(root):
    digest = hashlib.sha256()
    assets = root / 'Assets'
    for p in sorted(assets.rglob('*')):
        if not p.is_file() or p.relative_to(assets).parts[0] in ('scenes', 'Modules'):
            continue
        digest.update(p.relative_to(assets).as_posix().encode())
        digest.update(b'\0')
        if p.suffix == '.csx' and (p.name.startswith('SB') or p.name == 'SuperuserModules.csx'):
            digest.update(instrument(p.read_text(), p).encode())
        else:
            digest.update(p.read_bytes())
    for path, data in fixtures(root):
        digest.update(path.encode())
        digest.update(data)
    return digest.hexdigest()
