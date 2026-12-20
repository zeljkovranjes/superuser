import { createHash, createHmac, createPrivateKey, createPublicKey, randomBytes, sign, verify } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';

export const digest = value => createHash('sha256').update(value).digest('hex');
export const mac = (key, value) => createHmac('sha256', key).update(value).digest('hex');
export const hex64 = /^[a-f0-9]{64}$/;
export const hex32 = /^[a-f0-9]{32}$/;
const semver = /^\d{1,8}\.\d{1,8}\.\d{1,8}$/;

function message({ source, version, build }, { key, enabled, expires }, now) {
  if (enabled !== true || typeof source !== 'string' || typeof key !== 'string' || typeof version !== 'string' || typeof build !== 'string'
      || !hex64.test(source) || !hex64.test(key) || !semver.test(version) || !semver.test(build)
      || !Number.isSafeInteger(expires) || expires <= now) throw new Error('No current enrollment');
  return Buffer.from(['telemetry-v1', 'basicanticheat', version, build, source, digest('server\n' + key), expires].join('\n'));
}

function p256(key) {
  if (key.asymmetricKeyType !== 'ec' || key.asymmetricKeyDetails?.namedCurve !== 'prime256v1') throw new Error('Require P-256');
  return { key, dsaEncoding: 'ieee-p1363' };
}

// Sign offline. Never pass credentials via argv, print them, or overwrite an existing enrollment.
export function enroll(privateFile, source, version, build, expires, output) {
  const server = { key: randomBytes(32).toString('hex'), enabled: true, expires: Number(expires) };
  const doc = { source, version, build, servers: [server] };
  server.signature = sign('sha256', message(doc, server, Date.now()), p256(createPrivateKey(readFileSync(privateFile)))).toString('base64url');
  writeFileSync(output, JSON.stringify(doc) + '\n', { flag: 'wx', mode: 0o600 });
}

export function approval(publicFile, enrollmentFile, now) {
  const doc = JSON.parse(readFileSync(enrollmentFile, 'utf8'));
  if (!Array.isArray(doc.servers) || doc.servers.length !== 1) throw new Error('Single-server enrollment required');
  const [server] = doc.servers;
  const bytes = message(doc, server, now);
  const signature = Buffer.from(server.signature, 'base64url');
  const pem = readFileSync(publicFile, 'utf8');
  if (!pem.startsWith('-----BEGIN PUBLIC KEY-----') || signature.length !== 64 || signature.toString('base64url') !== server.signature
      || !verify('sha256', bytes, p256(createPublicKey(pem)), signature)) throw new Error('Owner signature required');
  const { source, version, build } = doc;
  const { key, expires } = server;
  return { source, version, build, expires, key, scope: digest(bytes), server: digest('server\n' + key) };
}
