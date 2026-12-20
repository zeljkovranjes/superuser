import { randomBytes } from 'node:crypto';
import { existsSync, mkdirSync, openSync, closeSync, readFileSync, readdirSync, renameSync, rmSync, statSync, watch, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { gzipSync } from 'node:zlib';
import { approval, digest, enroll, hex32, hex64, mac } from './approval.mjs';

const endpoint = 'https://api.chomnr.com/sbox/superuser/v1/telemetry';
const halfDay = 12 * 3600_000;
// 8 MiB FIFO + 64 * 16 KiB incoming files + two atomic copies of a <= 256 KiB journal.
const capacity = 8 * 1024 * 1024;
const id = n => randomBytes(n).toString('hex');
const stamp = sequence => sequence.toString(16).padStart(16, '0') + id(8);
const remove = path => rmSync(path, { force: true });
const keys = (obj, list) => Object.keys(obj).length === list.length && list.every(k => Object.hasOwn(obj, k));
const scalar = value => Number.isFinite(value) && Math.abs(value) <= 1e8;
const optionalHash = value => value === '' || typeof value === 'string' && hex64.test(value);
const moments = new Set([29, 30, 32, 33, 35, 36]);
const profile = (values, weapon) => Array.isArray(values) && (values.length === 0 || weapon && values.length === 101
  && values.every((n, i) => scalar(n) || moments.has(i) && Number.isFinite(n) && Math.abs(n) <= 1e15));

function atomic(path, value) {
  writeFileSync(path + '.next', value, { mode: 0o600, flush: true });
  renameSync(path + '.next', path);
}

// Rebuild only the typed payload. Never forward an arbitrary file, string, URL or extra property.
function record(input, scope) {
  const { session, scope: pin, row, weapon } = JSON.parse(input);
  if (pin !== scope || typeof session !== 'string' || !hex32.test(session) || typeof row?.event !== 'string' || !hex64.test(row.event)
      || !Number.isSafeInteger(row.ts) || row.ts < 1e12 || row.ts >= 1e13 || typeof weapon !== 'string') return;
  if (keys(row, ['event', 'ts', 'label'])) {
    if (weapon === '' && ['confirmed_ban', 'confirmed_kick', 'staff_dismissed_false_positive'].includes(row.label)) return { session, row };
    return;
  }
  if (!keys(row, ['event', 'player', 'ts', 'map', 'mode', 'label', 'check_name', 'vl', 'total_vl', 'samples', 'profile'])
      || !optionalHash(row.player) || !row.player || !optionalHash(row.map) || !optionalHash(row.mode)
      || typeof row.check_name !== 'string' || !/^[a-z_]{1,48}$/.test(row.check_name)
      || row.label !== (row.check_name === 'baseline' ? 'clean_baseline' : 'suspicious')
      || !scalar(row.vl) || !scalar(row.total_vl) || !profile(row.profile, weapon) || !Array.isArray(row.samples)
      || row.samples.length < 6 || row.samples.length > 10
      || !row.samples.every(v => Array.isArray(v) && v.length === 42 && v.every(scalar))) return;
  if (weapon) {
    const parts = weapon.split(',');
    if (weapon.length > 1024 || parts.length !== 24 || !parts.slice(0, 3).every(optionalHash)
        || !parts.slice(3).every(v => /^-?(0|[1-9]\d{0,8})(\.\d{1,12})?$/.test(v) && scalar(Number(v)))) return;
  }
  row.weapon_hash = weapon ? digest(weapon) : '';
  return { session, row, weapon };
}

async function post(url, options) {
  const response = await fetch(url, options);
  let body = '';
  for await (const part of response.body) {
    if (part.length + body.length > 4096) throw new Error('Invalid receipt');
    body += Buffer.from(part).toString();
  }
  return { status: response.status, receipt: JSON.parse(body) };
}

export class Relay {
  constructor(pub, config, data, transport = post) {
    this.pub = pub;
    this.config = config;
    this.path = join(data, 'superuser/private/training');
    this.queue = join(this.path, 'queue');
    this.inbox = join(this.path, 'inbox');
    this.withdrawal = join(this.path, 'withdraw');
    this.grant = join(this.path, 'grant.json');
    this.ipc = join(this.path, 'local.key');
    this.live = join(this.path, 'live');
    this.file = join(this.queue, 'journal');
    this.transport = transport;
    mkdirSync(this.inbox, { recursive: true, mode: 0o700 });
    mkdirSync(this.queue, { recursive: true, mode: 0o700 });
    this.epoch = id(16);
    this.last = 0;
  }

  // A scope covers the exact release, server, and approval expiry. No carryover on re-enrollment.
  authorize(now) {
    let auth;
    try { auth = approval(this.pub, this.config, now); } catch { this.revoke(); return; }
    if (this.auth && auth.scope !== this.auth.scope) this.revoke();
    if (!this.auth || now - this.last >= 1000) {
      const { source, version, build, scope, expires } = auth;
      // This short-lived local permission cannot authenticate to the registry or to ingest.
      if (!this.auth) {
        this.secret = id(32);
        atomic(this.ipc, this.secret);
      }
      const module = 'basicanticheat';
      const salt = mac(auth.key, 'private-pseudonyms-v1');
      const proof = mac(this.secret, ['grant-v1', module, version, build, source, scope, this.epoch, salt, now, expires].join('\n'));
      atomic(this.grant, JSON.stringify({ module, source, version, build, scope, expires, epoch: this.epoch, stamp: now, salt, proof }));
      this.last = now;
    }
    this.auth = auth;
    const consent = this.consent(now);
    if (!consent) this.controller?.abort();
    return consent;
  }

  consent(now) {
    if (existsSync(this.withdrawal)) {
      this.purge();
      remove(this.withdrawal);
      return;
    }
    if (!existsSync(this.live)) return;
    const text = readFileSync(this.live, 'utf8');
    if (text === 'off') { this.purge(); return; }
    const [op, epoch, scope, session, clock] = text.split(' ');
    const age = now - Number(clock);
    if (epoch !== this.epoch || scope !== this.auth?.scope || !hex32.test(session) || !Number.isSafeInteger(age) || age < 0) return;
    if (op === 'active' && age < 3000 || op === 'flush' && age < 30_000) return op;
  }

  purge() {
    this.controller?.abort();
    this.state = undefined;
    this.files = [];
    for (const folder of [this.inbox, this.queue]) {
      for (const file of readdirSync(folder)) remove(join(folder, file));
    }
  }

  revoke() {
    this.auth = undefined;
    this.epoch = id(16);
    remove(this.grant);
    remove(this.ipc);
    this.purge();
  }

  save() {
    const payload = JSON.stringify(this.state);
    if (payload.length > 256 * 1024 - 65) throw new Error('Journal limit');
    atomic(this.file, mac(this.auth.key, 'journal\n' + payload) + '\n' + payload);
  }

  recover() {
    if (this.state) return;
    if (existsSync(this.file) && statSync(this.file).size <= 256 * 1024) {
      const data = readFileSync(this.file, 'utf8');
      const payload = data.slice(65);
      if (mac(this.auth.key, 'journal\n' + payload) === data.slice(0, 64)) {
        const state = JSON.parse(payload);
        if (state.scope === this.auth.scope) this.state = state;
      }
    }
    this.state ??= { scope: this.auth.scope, through: 0, next: 0, failures: 0, sent: [], drain: false };
    this.files = [];
    this.bytes = 0;
    for (const name of readdirSync(this.queue).sort()) {
      if (!/^q-\d{16}\.row$/.test(name)) continue;
      const index = Number(name.slice(2, -4));
      const path = join(this.queue, name);
      const size = Math.ceil(statSync(path).size / 4096) * 4096;
      if (index <= this.state.through || size > 16384) { remove(path); continue; }
      this.files.push({ index, path, size });
      this.bytes += size;
    }
  }

  drop() {
    const { path, size } = this.files.shift();
    remove(path);
    this.bytes -= size;
  }

  read(path) {
    const line = readFileSync(path, 'utf8');
    if (!line.endsWith('\n')) return;
    try { return record(line, this.auth.scope); } catch { return; }
  }

  collect(now) {
    this.recover();
    for (const name of readdirSync(this.inbox).filter(n => /^i-\d{18}\.row$/.test(n)).sort()) {
      const input = join(this.inbox, name);
      const { size: length, mtimeMs } = statSync(input);
      const size = Math.ceil(length / 4096) * 4096;
      if (size > 16384 || !this.read(input)) {
        // Breen closes an ASCII line after the final newline. Do not race an open partial write.
        if (now - mtimeMs > 3000) remove(input);
        continue;
      }
      while (this.bytes + size > capacity || this.files.length >= 4096) {
        // A receiver may already have reserved this batch. Keep the exact pending gzip
        // in the separate bounded journal even after evicting its redundant source rows.
        this.drop();
      }
      const index = (this.files.at(-1)?.index ?? this.state.pending?.through ?? this.state.through) + 1;
      const path = join(this.queue, `q-${String(index).padStart(16, '0')}.row`);
      renameSync(input, path);
      this.files.push({ index, path, size });
      this.bytes += size;
    }
    while (this.files.length) {
      const item = this.read(this.files[0].path);
      if (item && item.row.ts >= now - 30 * 86_400_000) break;
      this.drop();
    }
  }

  prepare(now, shutdown) {
    const state = this.state;
    if (state.pending) return state.pending;
    if (!this.files.length) return;
    const first = this.read(this.files[0].path);
    if (!state.drain && !shutdown && this.files.length < 64 && this.bytes < 65536 && now - first.row.ts < halfDay) return;
    const { version, build, source, server } = this.auth;
    const sequenceFile = join(this.path, 'sequence');
    const previous = existsSync(sequenceFile) ? Number(readFileSync(sequenceFile, 'utf8')) : 0;
    const sequence = Math.max(previous + 1, now);
    if (!Number.isSafeInteger(sequence)) throw new Error('Sequence unavailable');
    const host = first.session;
    const session = state.host === host ? state.session : host;
    const known = new Set(state.session === session ? state.sent : []);
    const batch = stamp(sequence);
    const body = { schema: 1, server, session, batch, sequence, module: 'basicanticheat', version, build, source, weapon_catalog: {}, rows: [] };
    let size = 0;
    const weapons = new Set();
    for (const file of this.files) {
      // Leave space for hash references and the envelope even for incompressible inputs.
      if (body.rows.length >= 128 || size + file.size > 100 * 1024) break;
      const item = this.read(file.path);
      if (!item || item.session !== host || !!item.row.player !== !!first.row.player) break;
      if (item.weapon) {
        weapons.add(item.row.weapon_hash);
        if (weapons.size > 32) break;
        if (!known.has(item.row.weapon_hash)) {
          if (known.size >= 256) {
            if (body.rows.length) break;
            // The server limits one catalog to 256 distinct fingerprints.
            body.session = id(16);
            known.clear();
          }
          known.add(item.row.weapon_hash);
          body.weapon_catalog[item.row.weapon_hash] = item.weapon;
        }
      }
      body.rows.push(item.row);
      size += file.size;
    }
    const plain = JSON.stringify(body);
    const gzip = gzipSync(plain);
    if (plain.length > 512 * 1024 || gzip.length > 128 * 1024) throw new Error('Batch limit');
    atomic(sequenceFile, String(sequence));
    state.pending = { batch, sequence, host, session: body.session, specs: Object.keys(body.weapon_catalog), through: this.files[body.rows.length - 1].index,
      gzip: gzip.toString('base64') };
    state.drain = true;
    this.save();
    return state.pending;
  }

  async tick(now = Date.now()) {
    const op = this.authorize(now);
    if (!op) return;
    this.collect(now);
    const state = this.state;
    if (this.controller || now < state.next) return;
    const packet = this.prepare(now, op === 'flush');
    if (!packet || !this.consent(now)) return;
    const { key } = this.auth;
    const body = Buffer.from(packet.gzip, 'base64');
    const nonce = stamp(packet.sequence);
    const selector = digest(key).slice(0, 16);
    const sig = mac(key, ['telemetry', selector, now, nonce, digest(body)].join('\n'));
    const controller = this.controller = new AbortController();
    let verified = false;
    try {
      const { status, receipt } = await this.transport(endpoint, { method: 'POST', redirect: 'error', body,
        signal: AbortSignal.any([controller.signal, AbortSignal.timeout(15000)]), headers: {
          'Content-Type': 'application/gzip', Authorization: `SBreen ${selector}:${now}:${nonce}:${sig}` } });
      const accepted = status === 200 && receipt.ok === true && receipt.batch === packet.batch;
      verified = accepted && receipt.trust_status === 'verified';
      if (!verified && !(accepted && receipt.trust_status === 'quarantine')
          && !(status === 409 && receipt.ok === false && receipt.error === 'Duplicate batch.')) throw new Error('Unacknowledged');
    } catch {
      if (!controller.signal.aborted && this.state === state) {
        state.failures = Math.min(10, state.failures + 1);
        state.next = now + Math.min(1800_000, 5000 * 2 ** (state.failures - 1));
        this.save();
      }
      return;
    } finally { this.controller = undefined; }
    if (controller.signal.aborted || this.state !== state || state.pending !== packet) return;
    if (packet.session !== state.session) { state.host = packet.host; state.session = packet.session; state.sent = []; }
    if (verified) state.sent = [...new Set([...state.sent, ...packet.specs])].slice(-256);
    state.next = state.failures = 0;
    state.through = packet.through;
    state.drain = this.files.at(-1)?.index > state.through;
    delete state.pending;
    this.save();
    while (this.files.length && this.files[0].index <= state.through) this.drop();
  }
}

function run(pub, config, data) {
  const relay = new Relay(pub, config, data);
  const lock = join(relay.path, 'relay.lock');
  if (existsSync(lock)) {
    const previous = Number(readFileSync(lock, 'utf8'));
    try { process.kill(previous, 0); }
    catch (error) { if (error.code === 'ESRCH') remove(lock); }
  }
  const fd = openSync(lock, 'wx', 0o600);
  try { writeFileSync(fd, String(process.pid)); } finally { closeSync(fd); }
  const cleanup = () => { relay.controller?.abort(); remove(relay.grant); remove(relay.ipc); remove(lock); };
  process.on('exit', cleanup);
  process.once('SIGINT', () => process.exit(0));
  process.once('SIGTERM', () => process.exit(0));
  const fail = () => { console.error('Training relay unavailable. Check private configuration and storage.'); process.exit(1); };
  const step = () => relay.tick().catch(fail);
  watch(relay.path, (_, file) => {
    if (file !== 'live' && file !== 'withdraw') return;
    try {
      if (file === 'withdraw') { relay.consent(Date.now()); return; }
      const text = readFileSync(relay.live, 'utf8');
      if (text === 'off') relay.purge();
      else if (text === 'stop') relay.controller?.abort();
    } catch { fail(); }
  }).on('error', fail);
  step();
  setInterval(step, 500);
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  const [, , command, ...args] = process.argv;
  try {
    if (command === 'sign' && args.length === 6) enroll(...args);
    else if (command === 'run' && args.length === 3) {
      if (process.env.SUPERUSER_TRAINING_ENABLED === 'true') run(...args);
      else console.log('Training relay disabled.');
    }
    else throw new Error('Arguments');
  } catch {
    console.error('Training relay refused. Check single-instance lock, private files and arguments: sign private.pem source version build expiresMs enrollment.json | run public.pem enrollment.json server-data-directory');
    process.exitCode = 1;
  }
}
