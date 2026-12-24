#!/usr/bin/env bash
# Shared boundary for the normal check and build-any-game.sh. The build consumes this exact file list.
set -euo pipefail
cd "$(dirname "$0")/.."
python3 - "$@" <<'PY'
import argparse
import os
from pathlib import Path
import re

parser = argparse.ArgumentParser()
parser.add_argument('--manifest', type=argparse.FileType('wb'), help='NUL-separated shared asset paths, relative to Assets')
args = parser.parse_args()


def sandbox_only(path):
    parts = path.parts
    return (parts[:2] == ('Code', 'Sandbox') or
            (parts[0] == 'Modules' and len(parts) >= 3 and
             (parts[1] in ('Gameplay', 'PropProtection', 'PlayerCommands', 'Prefixes') or parts[2] == 'Sandbox')))


# Keep line numbers for diagnostics, and check expressions inside interpolated strings.
noncode = re.compile(r'''//[^\n]*|/\*.*?\*/|""".*?"""|@"(?:[^"]|"")*"|'(?:[^'\\]|\\.)*'|\$?"(?:[^"\\]|\\.)*"''', re.S)


def strip(match):
    text = match.group()
    if text.startswith('$"'):
        return ' ' + ' '.join(re.findall(r'(?<!\{)\{([^{}]*)\}', text)) + ' '
    return ' ' + '\n' * text.count('\n')


def code(path):
    return noncode.sub(strip, path.read_text(encoding='utf-8-sig'))


root = Path('Assets')
shared = []
private_types = set()
for asset in sorted(root.rglob('*')):
    if not asset.is_file():
        continue
    relative = asset.relative_to(root)
    if sandbox_only(relative):
        if asset.suffix == '.csx':
            private_types.update(re.findall(r'\b(?:class|enum)\s+(\w+)', code(asset)))
    elif not asset.name.endswith(('.meta', '.scene_c')) and '.sbox' not in relative.parts:
        shared.append(asset)

# Player and Permissions are common member names: count type-like uses, not e.g. arguments.Player(...).
strict = ('PlayerData|PlayerCarry|PlayerCarryEvent|PlayerInventory|PlayerDiedParams|PlayerDamageParams|ServerSettings|'
          'SandboxVoice|GameManager|BanSystem|ConnectingEvent|IConnectionEvents|ISpawnEvents|ISpawner|IPhysgunEvent|'
          'ICarryEvent|IToolActionEvents|IToolgunEvent|IAdminEvents|AdminActionEvent|IPlayerEvents|ICleanupEvents|'
          'CleanupSystem|IUndoEvents|UndoSystem|ISaveEvents|IControlEvents|IExplosionEvents|IContextMenuEvent|IMenuBarEvent|'
          'IHudEvents|Global|ToolMode|ToolInput|Physgun|BaseSandboxWeapon|Scoreboard|ScoreboardRow|Nameplate|SpawnMenuHost|'
          'UISheet|UIButton|UIDropdown|UIModal|UISlider|UICheckbox|DrivenProp|CameraEntity|GamePreferences|'
          'DuplicatorSpawner|DuplicatorTool|DuplicationData|WorkshopBrowser|WorkshopIcon|DupesLocal|LocalDupeIcon|DragHandler|DragData')
both = r'(?:Player|Permissions)'
pattern = re.compile(rf'(?<![.\w])(?:{strict})\b|<\s*{both}\s*>|\b{both}\s+[a-z_]\w*\s*[=;,)]|'
                     rf'[:,][ \t]*{both}\b(?!\s*\()|\b(?:new|is|as)\s+{both}\b|'
                     r'(?<![.\w])Permissions\s*\.\s*(?:Has|Admin|All|Allows|Refresh)\b')
private = re.compile(r'\b(?:' + '|'.join(sorted(private_types)) + r')\b') if private_types else None
failed = False
for asset in shared:
    if asset.suffix != '.csx':
        continue
    text = code(asset)
    for regex in (private, pattern):
        if regex is None:
            continue
        for hit in regex.finditer(text):
            line = text.count('\n', 0, hit.start()) + 1
            print(f'{asset}:{line}: Sandbox-only reference: {hit.group().strip()}')
            failed = True
if failed:
    raise SystemExit(1)
if args.manifest:
    for asset in shared:
        args.manifest.write(os.fsencode(asset.relative_to(root)) + b'\0')
else:
    print(f'No Sandbox references in shared scripts ({len(private_types)} adapter types checked).')
PY
