import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from sync import EXPIRY, MARKER, grant, requested, update


class ServerGrants(unittest.TestCase):
    def test_allowlist_preserves_manual_users_and_revokes_on_timeout(self):
        with TemporaryDirectory() as directory:
            path = Path(directory) / 'users.json'
            source = Path(directory) / 'native.json'
            a, b, c = '76561199000000001', '76561199000000002', '76561199000000003'
            original = [{'steamId': int(b), 'name': 'Manual', 'claims': ['sandbox.drive']}]
            path.write_text(json.dumps(original))
            allowed = dict([grant(a + '=sandbox.noclip'), grant(b + '=admin')])
            source.write_text(json.dumps({a: ['admin', 'sandbox.noclip'], b: ['admin'], c: ['admin']}))
            stamp = source.stat().st_mtime
            update(path, allowed, requested(source, stamp))
            native = json.loads(path.read_text())
            self.assertEqual(native, original + [{'SteamId': int(a), 'Name': 'Superuser', 'Claims': [MARKER, 'sandbox.noclip']}])
            update(path, allowed, requested(source, stamp + EXPIRY))
            self.assertEqual(json.loads(path.read_text()), original)
            update(path, allowed, {a: ['sandbox.noclip']})
            update(path, allowed, {a: []})
            self.assertEqual(json.loads(path.read_text()), original)

    def test_malformed_files_do_not_restore_grants_or_erase_configuration(self):
        with TemporaryDirectory() as directory:
            path = Path(directory) / 'users.json'
            path.write_text('[{')
            self.assertEqual(requested(path, path.stat().st_mtime), {})
            with self.assertRaises(ValueError):
                update(path, {}, {})
            self.assertEqual(path.read_text(), '[{')
