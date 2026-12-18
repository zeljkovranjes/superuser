"""Sync approved native claims on a dedicated s&box server. Run before the server, as its user."""
import argparse
import json
import os
from pathlib import Path
import re
import signal
import sys
import tempfile
import time

MARKER = 'superuser.delegated'
EXPIRY = 15


def grant(value):
    user, _, text = value.partition('=')
    names = set(text.split(','))
    if not re.fullmatch(r'7656[0-9]{13}', user) or MARKER in names or not all(
        re.fullmatch(r'[a-z][a-z0-9_-]*(?:\.[a-z][a-z0-9_-]*)*', name) for name in names
    ):
        raise argparse.ArgumentTypeError('expected SteamID=permission[,permission...]')
    return user, names


def requested(path, now):
    # Game data is not trusted. A lost heartbeat, partial write or malformed request revokes grants.
    try:
        with path.open('rb') as source:
            stat = os.fstat(source.fileno())
            if not 0 <= now - stat.st_mtime < EXPIRY or stat.st_size > 4_194_304:
                return {}
            data = json.loads(source.read(4_194_305))
            return data if isinstance(data, dict) else {}
    except (OSError, ValueError, RecursionError):
        return {}


def merge(users, allowed, wanted):
    if not isinstance(users, list):
        raise ValueError('expected an array in users.json')
    kept = []
    manual = set()
    for row in users:
        if not isinstance(row, dict):
            raise ValueError('invalid entry in users.json')
        fields = {key.lower(): value for key, value in row.items()}
        claims = fields.get('claims', [])
        user = str(fields.get('steamid', ''))
        if len(fields) != len(row) or not user.isdecimal() or not isinstance(claims, list):
            raise ValueError('invalid user or claims in users.json')
        if MARKER not in claims:
            kept.append(row)
            manual.add(str(int(user)))
    for user, ceiling in allowed.items():
        asks = wanted.get(user)
        if user in manual or not isinstance(asks, list) or len(asks) > 128:
            continue
        names = sorted(ceiling.intersection(name for name in asks if isinstance(name, str)))
        if names:
            kept.append({'SteamId': int(user), 'Name': 'Superuser', 'Claims': [MARKER, *names]})
    return kept


def update(path, allowed, wanted):
    if path.is_symlink():
        raise ValueError('use the real path to users.json')
    previous = path.read_bytes() if path.exists() else None
    users = [] if previous is None else json.loads(previous.decode('utf-8-sig'))
    result = merge(users, allowed, wanted)
    if result == users and previous is not None:
        return
    with tempfile.NamedTemporaryFile('w', dir=path.parent, delete=False) as file:
        tmp = Path(file.name)
        json.dump(result, file, indent=2)
        file.write('\n')
    try:
        if (path.read_bytes() if path.exists() else None) != previous:
            raise ValueError('users.json changed during sync; not replacing it')
        os.replace(tmp, path)
    finally:
        tmp.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('users', type=Path)
    parser.add_argument('requests', type=Path)
    parser.add_argument('--allow', required=True, action='append', type=grant, metavar='STEAMID=CLAIM,...')
    args = parser.parse_args()
    if args.users.name != 'users.json' or args.users.resolve() == args.requests.resolve():
        parser.error('specify config/users.json and a separate native.json')
    allowed = dict(args.allow)
    if len(allowed) != len(args.allow):
        parser.error('combine grants for the same Steam ID in one --allow')
    stopping = False

    def stop(*_):
        nonlocal stopping
        stopping = True

    signal.signal(signal.SIGTERM, stop)
    signal.signal(signal.SIGINT, stop)
    try:
        update(args.users, allowed, {})
        while not stopping:
            time.sleep(1)
            if not stopping:
                update(args.users, allowed, requested(args.requests, time.time()))
    finally:
        update(args.users, allowed, {})


if __name__ == '__main__':
    try:
        main()
    except (ValueError, OSError) as exc:
        sys.exit(f'Permission sync stopped, check users.json before restarting: {exc}')
