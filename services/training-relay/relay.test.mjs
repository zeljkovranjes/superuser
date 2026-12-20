import assert from 'node:assert/strict';
import { createHash, createHmac, generateKeyPairSync, randomBytes } from 'node:crypto';
import { once } from 'node:events';
import { existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { gunzipSync } from 'node:zlib';
import { enroll } from './approval.mjs';
import { Relay } from './relay.mjs';

const hex = count => randomBytes(count).toString('hex');
const sha = bytes => createHash('sha256').update(bytes).digest('hex');
const json = path => JSON.parse(readFileSync(path, 'utf8'));

async function fixture(t) {
  const dir = mkdtempSync(join(tmpdir(), 'training-'));
  const [pub, priv, config] = ['owner.pub', 'owner.key', 'enrollment'].map(name => join(dir, name));
  const { privateKey, publicKey } = generateKeyPairSync('ec', { namedCurve: 'prime256v1' });
  writeFileSync(pub, publicKey.export({ type: 'spki', format: 'pem' }));
  writeFileSync(priv, privateKey.export({ type: 'pkcs8', format: 'pem' }));
  const now = Date.now();
  enroll(priv, hex(32), '1.0.0', '2.1.0', now + 86400_000, config);
  const enrollment = json(config);
  const key = enrollment.servers[0].key;
  const session = hex(16);
  const requests = [];
  const server = createServer(async (req, res) => {
    const chunks = [];
    for await (const chunk of req) chunks.push(chunk);
    const gzip = Buffer.concat(chunks);
    const body = JSON.parse(gunzipSync(gzip));
    const { authorization, 'content-type': type, 'content-encoding': encoding } = req.headers;
    const [scheme, credentials] = authorization.split(' ');
    const [selector, clock, nonce, signature] = credentials.split(':');
    const expected = createHmac('sha256', key).update(`telemetry\n${selector}\n${clock}\n${nonce}\n${sha(gzip)}`).digest('hex');
    const prefix = body.sequence.toString(16).padStart(16, '0');
    const valid = scheme === 'SBreen' && selector === sha(key).slice(0, 16) && nonce.startsWith(prefix) && body.batch.startsWith(prefix)
      && expected === signature && body.server === sha('server\n' + key) && req.method === 'POST' && req.url === '/sbox/superuser/v1/telemetry'
      && type === 'application/gzip' && !encoding && !JSON.stringify(body).includes(key) && !authorization.includes(key);
    requests.push({ valid, gzip, body, nonce });
    if (fixtureState.hold) return;
    res.statusCode = fixtureState.offline ? 503 : 200;
    res.end(JSON.stringify({ ok: !fixtureState.offline, trust_status: fixtureState.trust, batch: body.batch }));
  });
  server.listen(0, '127.0.0.1');
  await once(server, 'listening');
  t.after(() => { server.closeAllConnections(); server.close(); rmSync(dir, { recursive: true, force: true }); });
  function start() {
    const relay = new Relay(pub, config, dir);
    const post = relay.transport;
    // Use the real sender against a process-local HTTP server. No public host is ever contacted.
    relay.transport = (url, options) => {
      assert.equal(url, 'https://api.chomnr.com/sbox/superuser/v1/telemetry');
      return post(`http://127.0.0.1:${server.address().port}${new URL(url).pathname}`, options);
    };
    return relay;
  }
  let serial = 0;
  const fixtureState = { now, config, enrollment, start, requests, server, trust: 'verified',
    async activate(relay, at = now, op = 'active') {
      await relay.tick(at);
      const grant = json(relay.grant);
      assert.ok(!JSON.stringify(grant).includes(key));
      const message = ['grant-v1', grant.module, grant.version, grant.build, grant.source, grant.scope, grant.epoch, grant.salt, grant.stamp, grant.expires];
      assert.equal(grant.proof, createHmac('sha256', readFileSync(relay.ipc)).update(message.join('\n')).digest('hex'));
      writeFileSync(relay.live, `${op} ${grant.epoch} ${grant.scope} ${session} ${at}`);
    },
    enqueue(relay, weapon = '', size = 0) {
      const event = hex(32);
      const input = { scope: json(relay.grant).scope, session, weapon, row: { event, ts: now, player: hex(32), map: '', mode: '',
        label: 'clean_baseline', check_name: 'baseline', vl: 0, total_vl: 0,
        samples: Array.from({ length: 6 }, () => [500, ...Array(41).fill(0)]), profile: [] } };
      writeFileSync(join(relay.inbox, `i-${String(++serial).padStart(18, '0')}.row`), JSON.stringify(input).padEnd(size) + '\n');
      return event;
    } };
  return fixtureState;
}

test('fail closed on wrong pin, disabled server, expiry, forged heartbeat and opt-out', async t => {
  const f = await fixture(t);
  const relay = f.start();
  for (const mutate of [d => d.source = hex(32), d => d.build = '1.1.1', d => d.servers[0].enabled = false, d => d.servers[0].key = hex(32)]) {
    const doc = structuredClone(f.enrollment);
    mutate(doc);
    writeFileSync(f.config, JSON.stringify(doc));
    await relay.tick(f.now);
    assert.equal(existsSync(relay.grant), false);
  }
  writeFileSync(f.config, JSON.stringify(f.enrollment));
  await f.activate(relay);
  f.enqueue(relay);
  writeFileSync(relay.live, `flush ${hex(16)} ${hex(32)} ${hex(16)} ${f.now}`);
  await relay.tick(f.now);
  writeFileSync(relay.live, 'off');
  await relay.tick(f.now);
  assert.deepEqual(readdirSync(relay.queue), []);
  await relay.tick(f.now + 86400_000);
  assert.equal(existsSync(relay.grant), false);
  assert.deepEqual(readdirSync(relay.inbox), []);
  assert.equal(f.requests.length, 0);
});

test('threshold, signed gzip, offline restart, bounded retry and per-session mechanical dedup', async t => {
  const f = await fixture(t);
  let relay = f.start();
  await f.activate(relay);
  const spec = [hex(32), '', '', ...Array(21).fill(1)].join(',');
  const first = f.enqueue(relay, spec);
  await relay.tick(f.now);
  assert.equal(f.requests.length, 0);
  for (let i = 1; i < 64; i++) f.enqueue(relay, spec);
  f.offline = true;
  await relay.tick(f.now);
  assert.equal(f.requests.length, 1);
  assert.ok(f.requests[0].valid);
  assert.equal(f.requests[0].body.rows[0].event, first);
  assert.equal(f.requests[0].body.rows[0].weapon_hash, sha(spec));
  assert.deepEqual(f.requests[0].body.weapon_catalog, { [sha(spec)]: spec });
  relay = f.start();
  await f.activate(relay, f.now + 4000);
  await relay.tick(f.now + 4000);
  assert.equal(f.requests.length, 1);
  f.offline = false;
  await relay.tick(f.now + 5000);
  assert.deepEqual(f.requests[1].gzip, f.requests[0].gzip);
  assert.notEqual(f.requests[1].nonce, f.requests[0].nonce);
  await f.activate(relay, f.now + 6000, 'flush');
  f.enqueue(relay, spec);
  f.enqueue(relay, spec + '1');
  await relay.tick(f.now + 6000);
  const next = f.requests.at(-1);
  assert.ok(next.valid && next.body.sequence > f.requests[0].body.sequence);
  assert.deepEqual(next.body.weapon_catalog, { [sha(spec + '1')]: spec + '1' });
});

test('12-hour flush and withdrawal aborts an outstanding real request and purges it', async t => {
  const f = await fixture(t);
  const relay = f.start();
  await f.activate(relay);
  f.enqueue(relay);
  await relay.tick(f.now);
  const at = f.now + 12 * 3600_000;
  await f.activate(relay, at);
  f.hold = true;
  const incoming = once(f.server, 'request', { signal: AbortSignal.timeout(3000) });
  const sending = relay.tick(at);
  await incoming;
  const signal = relay.controller.signal;
  writeFileSync(relay.live, 'off');
  await relay.tick(at + 1);
  await sending;
  assert.equal(signal.aborted, true);
  assert.deepEqual(readdirSync(relay.queue), []);
  assert.equal(relay.state, undefined);
});

test('withdrawal survives rapid re-enrollment and cancels a persisted retry', async t => {
  const f = await fixture(t);
  const relay = f.start();
  await f.activate(relay, f.now, 'flush');
  f.offline = true;
  f.enqueue(relay);
  await relay.tick(f.now);
  assert.equal(f.requests.length, 1);
  writeFileSync(relay.withdrawal, 'off');
  f.offline = false;
  await relay.tick(f.now + 6000);
  await relay.tick(f.now + 7000);
  assert.equal(f.requests.length, 1);
  assert.deepEqual(readdirSync(relay.queue), []);
});

test('offline eviction keeps newest rows below 10 MB and preserves the immutable retry', async t => {
  const f = await fixture(t);
  const relay = f.start();
  await f.activate(relay);
  f.offline = true;
  let first, last;
  for (let chunk = 0; chunk < 10; chunk++) {
    for (let n = 0; n < 64; n++) {
      last = f.enqueue(relay, '', 16000);
      first ??= last;
    }
    await relay.tick(f.now);
  }
  const files = readdirSync(relay.queue).map(file => join(relay.queue, file));
  assert.ok(files.reduce((bytes, file) => bytes + statSync(file).size, 0) <= 10_000_000);
  assert.notEqual(json(relay.files[0].path).row.event, first);
  assert.equal(json(relay.files.at(-1).path).row.event, last);
  assert.equal(f.requests.length, 1);
  f.offline = false;
  await f.activate(relay, f.now + 6000);
  await relay.tick(f.now + 6000);
  assert.deepEqual(f.requests[1].gzip, f.requests[0].gzip);
  assert.equal(f.requests[1].body.rows[0].event, first);
});
