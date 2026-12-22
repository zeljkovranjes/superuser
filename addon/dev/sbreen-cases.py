#!/usr/bin/env python3
"""Run the sBreen catalog or filter by filename/function prefixes, e.g. --area math,game."""
import argparse
from collections import Counter, defaultdict
from datetime import datetime, timezone
from html import escape
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[1]
TESTS = ROOT / 'Tests/SBreen'
sys.dont_write_bytecode = True
sys.path.insert(0, str(TESTS / 'Harness'))
from vm2 import Session, build_id, remote

ENGINE = {'engine', 'expr', 'fire', 'render', 'editor', 'appearance', 'hooks', 'sample', 'tutorial', 'version', 'tag', 'weapon'}
CLIENT = {'editor', 'render', 'tutorial'}


def tutorials(manifest):
    docs = manifest.resolve().parents[1]

    def source(path):
        file = (docs / path).resolve()
        if not file.is_relative_to(docs / 'examples') or file.name != 'main.sbreen':
            raise ValueError(f'Invalid example source {path}')
        body = file.read_text()
        match = re.search(r'\bmodule\s+"([a-z][a-z0-9_]*)"', body)
        if not match:
            raise ValueError(f'No module header: {path}')
        return match[1], body

    for number, line in enumerate(manifest.read_text().splitlines(), 1):
        if not line.strip():
            continue
        item = json.loads(line)
        item['id'] = f'{manifest.name}:{number}'
        item['area'] = 'tutorials'
        item['module_id'], item['body'] = source(item['src'])
        if item.get('requires'):
            item['requires'] = json.dumps(dict(source(p) for p in item['requires']))
        item['script'] = {'rendered': 'render', 'invoked': 'engine'}.get(item.get('expect'), 'tutorial')
        yield item


def cases(folder):
    for path in sorted(folder.glob('*.jsonl')):
        for i, line in enumerate(path.read_text().splitlines(), 1):
            if not line.strip():
                continue
            case = json.loads(line)
            if not case.get('fn') or not (case.get('src') or case.get('script')) or ('expect' in case) == ('error' in case):
                raise ValueError(f'{path}:{i}: need fn, source or scenario, and one oracle')
            case['id'] = f'{path.name}:{i}'
            case['area'] = path.stem
            yield case


def offline(root, items):
    dotnet = os.getenv('DOTNET') or str(Path(os.getenv('DOTNET_ROOT', Path.home() / '.dotnet')) / 'dotnet')
    project = ROOT / 'Tools/SuperuserTests'
    subprocess.run([dotnet, 'build', str(project), '-v:q', '--nologo'], check=True, cwd=ROOT)
    dll = project / 'bin/Debug/net11.0/SuperuserTests.dll'
    groups = defaultdict(list)
    for item in items:
        script = item.get('script', '')
        groups[script if re.fullmatch(r'SB\w+\.\w+', script) else item['id']].append(item)
    payload = ''.join(json.dumps(g[0]) + '\n' for g in groups.values())
    proc = subprocess.run([dotnet, str(dll), '--catalog-cases'], cwd=root, input=payload, text=True, stdout=subprocess.PIPE)
    if proc.returncode:
        raise RuntimeError(proc.stdout[-5000:])
    lines = iter(proc.stdout.splitlines())
    catalog = set(json.loads(next(lines))['catalog'])
    for group, line in zip(groups.values(), lines, strict=True):
        result = json.loads(line)
        for item in group:
            item['result'] = result
    return catalog


def packs(items):
    # Separate expensive handlers by feature and keep each below the print/host budgets.
    by_area = defaultdict(list)
    modules = defaultdict(list)
    for item in items:
        script = item['script']
        if script in ('expr', 'fire'):
            by_area[(script, item['area'], item.get('setup', ''))].append(item)
        else:
            if item.get('with'):
                providers = {}
                for body in item['with']:
                    name = re.search(r'\bmodule\s+"([a-z][a-z0-9_]*)"', body)[1]
                    if name in providers or name == 'massprobe':
                        raise ValueError('Duplicate provider: ' + name)
                    providers[name] = body
                item['requires'] = json.dumps(providers)
            if item['area'] == 'exports' and 'expect' in item:
                # join runs once for each connected client. Require both complete replies.
                item['expect'] = item['expect'] + '\n' + item['expect']
            options = tuple((k, item[k]) for k in ('command', 'exercise', 'fire', 'text', 'class', 'surface', 'requires') if k in item)
            modules[(script, item['src'], options)].append(item)
    for (mode, src, options), group in modules.items():
        item = group[0]
        row = {'mode': mode, 'source': item.get('body', src), **dict(options)}
        if 'module_id' in item:
            row['module'] = item['module_id']
        yield row, group
    for (mode, area, setup), items in by_area.items():
        for start in range(0, len(items), 16):
            group = items[start:start + 16]
            row = {'mode': mode}
            src = 'module "massprobe" {}\n' + setup + '\n'
            if mode == 'fire':
                src += '\n'.join(t['src'] for t in group)
                row['fire'] = ','.join(t['fn'] for t in group)
            else:
                src += 'on("start")(){\n'
                for k, t in enumerate(group):
                    src += t.get('before', '') + f'print("{k}:" + text.string(' + t['src'] + '));\n'
                src += '}'
            row['source'] = src
            yield row, group


def chunks(items):
    batch = []
    size = 0
    for row, group in packs(items):
        width = len(json.dumps(row))
        isolated = row['mode'] in ('sample', 'tag', 'weapon') or row.get('exercise') == 'menu.guards'
        if batch and (len(batch) == 6 or size + width > 40000 or isolated):
            yield batch
            batch, size = [], 0
        if isolated:
            yield [(row, group)]
        else:
            batch.append((row, group))
            size += width
    if batch:
        yield batch


def engine(session, items):
    if any(item['fn'] == 'space.aim' for item in items):
        session.aim()
    # Query and render the fresh world before commands change player state.
    sequences = ([], [], [])
    for item in items:
        slot = 2 if item['area'] in ('mutations', 'sessions', 'contacts') else 1 if item['script'] == 'sample' else 0
        sequences[slot].append(item)
    for chunk in (chunk for sequence in sequences for chunk in chunks(sequence)):
        rows = [row for row, _ in chunk]
        if rows[0].get('exercise') == 'menu.guards':
            results = session.menu_guards(rows)
        else:
            results = session.batch('server', rows)
        if rows[0]['mode'] == 'sample' and not results[0].get('error'):
            # The first call subscribes the viewer. Collect exactly one 30-second
            # sampling window in the running game, not a succession of fresh modules.
            time.sleep(30)
            results = session.batch('server', [{'mode': 'collect'}])
        if rows[0]['mode'] == 'tag' and not results[0].get('error'):
            result = results[0]
            try:
                result['clients'] = {app: session.batch(app, rows)[0] for app in ('client1', 'client2')}
                for app, view in result['clients'].items():
                    if view.get('actual') != 'pass':
                        result['error'] = app + ': ' + view.get('error', view.get('actual'))
            finally:
                session.batch('server', [{'mode': 'collect'}])
        if rows[0]['mode'] == 'weapon' and results[0].get('error') == 'The weapon catalog is loading. Try again shortly.':
            first = results[0]
            deadline = time.monotonic() + 30
            check = '''var t=Game.ActiveScene.GetAllComponents<Component>().Select(x=>x.GetType().Assembly)
                .Distinct().Select(a=>a.GetType("SBWeaponHost")).First(t=>t!=null);
                return new { busy=t.GetMethod("Loading").Invoke(null,null) };'''
            while time.monotonic() < deadline and session.call('server', check)['busy']:
                time.sleep(0.25)
            if time.monotonic() < deadline:
                results = session.batch('server', rows)
                results[0]['first'] = first
        for (_, group), result in zip(chunk, results, strict=True):
            case = group[0]
            if case['area'] != 'exports' or 'error' not in case:
                continue
            # A rejected provider cannot receive calls. Run the same consumer with
            # a valid provider as a separate positive control and retain both traces.
            control = dict(mode='engine', source=case['src'], requires=json.dumps({
                'bankprobe': 'module "bankprobe" {version:"1.2.0"} on("exports.request")(sender,topic,data){exports.answer("balance","ok");}'
            }))
            observed = session.batch('server', [control])[0]
            observed['provider'] = control['requires']
            result['control'] = observed
            if not observed.get('error') and json.loads(observed.get('actual', '[]')) == [case['control']] * 2:
                result['hits'] = sorted(set(result.get('hits', [])) | set(observed.get('hits', [])))
        clients = [row for row in rows if row['mode'] in CLIENT]
        draws = {app: iter(session.batch(app, clients)) for app in ('client1', 'client2')} if clients else {}
        for (row, group), result in zip(chunk, results, strict=True):
            values = json.loads(result.get('actual', '[]'))
            if row['mode'] in CLIENT:
                observed = {app: next(replies) for app, replies in draws.items()}
                result['clients'] = observed
                result['hits'] = sorted(set.intersection(*(set(x.get('hits', [])) for x in observed.values())))
                result['ms'] += sum(x['ms'] for x in observed.values())
                for app, obs in observed.items():
                    if obs.get('error'):
                        result['error'] = app + ': ' + obs['error']
                    elif row['mode'] == 'tutorial':
                        if group[0]['expect'] not in obs['actual']:
                            result['error'] = app + ': missing tutorial output: ' + obs['actual'][:500]
                    elif int(obs['actual']) < 1:
                        result['error'] = app + ': empty UI tree'
                result['actual'] = observed['client1'].get('actual') if row['mode'] == 'tutorial' else 'rendered'
            for k, item in enumerate(group):
                hit = item['fn'] in result.get('hits', [])
                outcome = dict(result)
                if row['mode'] == 'expr':
                    outcome['actual'] = next((line.partition(':')[2] for line in values if line.startswith(f'{k}:')), None)
                elif row['mode'] == 'fire':
                    outcome['actual'] = 'fired' if hit else 'not fired'
                elif row['mode'] not in CLIENT:
                    outcome['actual'] = ('invoked' if hit else 'not invoked') if item.get('expect') == 'invoked' else '\n'.join(values)
                item['result'] = outcome
                item['module'] = row['source']


def record(item, build):
    res = item['result']
    fn = item['fn']
    err = res.get('error')
    expected = item.get('expect', item.get('error'))
    actual = err or res.get('actual')
    hits = res.get('hits', [])
    denial = 'error' in item
    passed = bool(err and expected in err) if denial else not err and (expected in actual if item.get('script') == 'tutorial' else actual == expected)
    reason = '' if passed else 'unexpected error' if err else 'expected refusal' if denial else 'wrong result'
    if fn not in hits:
        passed, reason = False, 'not invoked'
    return {'id': item['id'], 'function': fn, 'context': item.get('ctx', ''), 'script': item.get('script'),
            'source': item.get('src') or item['script'], 'module': item.get('module'), 'expected': expected,
            'providers': json.loads(item['requires']) if item.get('requires') else None,
            'control': res.get('control'),
            'actual': actual, 'deny': item.get('deny', False), 'error': err, 'pass': passed, 'reason': reason,
            'invoked': fn in hits, 'hits': hits, 'clients': res.get('clients'), 'first': res.get('first'), 'build': build,
            'time': datetime.now(timezone.utc).isoformat(), 'batch_ms': res.get('ms')}


def report(folder, records, summary):
    folder.mkdir(parents=True, exist_ok=True)
    with (folder / 'evidence.jsonl').open('w') as evidence, (folder / 'report.html').open('w') as page:
        page.write('<!doctype html><meta charset="utf-8"><title>sBreen catalog</title><style>body{font:15px system-ui;margin:2em}table{border-collapse:collapse;width:100%}td,th{padding:.55em;text-align:left;border-bottom:1px solid #ccc;vertical-align:top;white-space:pre-wrap;overflow-wrap:anywhere;max-width:34em}th{position:sticky;top:0;background:#eee}.bad{background:#fee}.good td:first-child{color:#176532}code{white-space:pre-wrap}</style><h1>sBreen catalog</h1>')
        page.write('<pre>' + escape(json.dumps(summary, indent=2)) + '</pre><table><thead><tr><th>Result<th>Function<th>Source<th>Expected<th>Actual<th>Batch ms<th>UTC</thead><tbody>')
        for r in sorted(records, key=lambda r: r['pass']):
            evidence.write(json.dumps(r, ensure_ascii=True) + '\n')
            good = r['pass']
            page.write('<tr class="' + ('good' if good else 'bad') + '">')
            for value in ('pass' if good else r['reason'], r['function'], r['source'], r['expected'], r['actual'], round(r['batch_ms'] or 0, 2), r['time']):
                page.write('<td>' + escape(str(value)) + '</td>')
            page.write('</tr>')
        page.write('</tbody></table>')
    print(json.dumps(summary, indent=2), flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, default=ROOT, help='addon snapshot with Assets, superuser.sbproj and Tests')
    parser.add_argument('--cases', type=Path, default=TESTS / 'Cases')
    parser.add_argument('--tutorials', type=Path, help='also run examples/tutorials.jsonl against this build')
    parser.add_argument('--tutorial-images', type=Path, help='JSON object mapping example slug to surface or empty string')
    parser.add_argument('--screenshots', help='comma-separated native scenarios: SBPanelKitScenario,SBStudioPickerScenario,SBRegistryScenario')
    parser.add_argument('--out', type=Path)
    parser.add_argument('--area', help='comma-separated case files, prefixes or catalog names')
    parser.add_argument('--offline', action='store_true', help='only run engine-free cases')
    parser.add_argument('--session', default=os.getenv('SBREEN_VM2_SESSION'), help='reuse VM2 session directory')
    parser.add_argument('--refresh', action='store_true', help='restart the specified session on this build')
    parser.add_argument('--destroy', action='store_true', help='stop and delete only the specified test session')
    args = parser.parse_args()
    if args.destroy:
        if not args.session:
            parser.error('--destroy requires --session')
        remote('destroy', Session(args.session).path)
        return 0
    out = args.out or Path(tempfile.mkdtemp(prefix='sbreen-evidence-'))
    all_items = list(cases(args.cases))
    if args.tutorials:
        all_items.extend(tutorials(args.tutorials))
    areas = args.area.split(',') if args.area else []
    items = [i for i in all_items if not areas or any(a in (i['area'], i['fn']) or i['fn'].startswith(a + '.') for a in areas)]
    pure = [i for i in items if i.get('script') not in ENGINE]
    live = [] if args.offline else [i for i in items if i.get('script') in ENGINE]
    if not pure and not live:
        parser.error('No matching cases')
    start = time.monotonic()
    build = build_id(args.root)
    catalog = offline(args.root, pure)
    uncovered = sorted(catalog - {item['fn'] for item in all_items})
    offline_time = time.monotonic() - start
    session = None
    if live:
        session = Session(args.session or remote('create'))
        print('VM2 session:', session.path, flush=True)
        if args.refresh or not args.session:
            session.start(args.root, build)
        session.check(build)
        engine(session, live)
    records = [record(item, build) for item in pure + live]
    failures = Counter(r['reason'] for r in records if not r['pass'])
    misses = sorted({r['function'] for r in records} - {r['function'] for r in records if r['invoked']})
    summary = dict(build=build, catalog=len(catalog), cases=len(records), passed=len(records) - failures.total(),
                   failed=failures.total(), reasons=failures, uncovered=uncovered, notInvoked=misses,
                   offline_s=round(offline_time, 3), vm2_s=round(time.monotonic() - start - offline_time, 3) if live else 0,
                   session=session.path if session else None, evidence=str(out / 'evidence.jsonl'))
    report(out, records, summary)
    screenshots = []
    if args.screenshots:
        if not session:
            parser.error('--screenshots needs a live case selection')
        screenshots = session.screenshots(args.root, out, args.screenshots.split(','))
    captured = True
    if args.tutorial_images:
        if not args.tutorials or not session:
            parser.error('--tutorial-images requires --tutorials and a live session')
        captured = session.tutorial_images(out / 'examples', args.tutorial_images, live)
    return int(bool(failures or uncovered or not captured or any(r['actual'] != 'pass' for r in screenshots)))


if __name__ == '__main__':
    raise SystemExit(main())
