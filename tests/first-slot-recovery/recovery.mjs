// Offline only, Node 24. No paths, persistence or implicit mapping.
import { crc32, gzipSync, inflateRawSync } from 'node:zlib';
import { createHash } from 'node:crypto';

const compressed = 16 << 20, expanded = 64 << 20;
const backups = new WeakMap();
const hash = s => createHash('sha256').update(s).digest('hex');
function requireValid(ok) {
  if (!ok) throw new Error('rejected');
}
function guarded(fn) {
  try { return fn(); }
  catch { throw new Error('offline recovery rejected'); } // never expose parser fragments
}

// Exactly one RFC 1952 member, including optional header fields. gunzip alone
// accepts concatenation and zero padding. Check the raw stream's actual end.
function unpack(input) {
  requireValid(Buffer.isBuffer(input) && input.length >= 18 && input.length <= compressed);
  const b = Buffer.from(input), end = b.length - 8, flags = b[3];
  requireValid(b.readUInt16LE() === 0x8b1f && b[2] === 8 && !(flags & 0xe0));
  let p = 10;
  if (flags & 4) p += 2 + b.readUInt16LE(p);
  for (const bit of [8, 16]) if (flags & bit) {
    const zero = b.indexOf(0, p);
    requireValid(zero >= p && zero < end);
    p = zero + 1;
  }
  if (flags & 2) {
    requireValid((crc32(b.subarray(0, p)) & 65535) === b.readUInt16LE(p));
    p += 2;
  }
  requireValid(p < end);
  const { buffer, engine } = inflateRawSync(b.subarray(p, end), { info: true, maxOutputLength: expanded });
  requireValid(engine.bytesWritten === end - p && crc32(buffer) === b.readUInt32LE(end) &&
    buffer.length === b.readUInt32LE(end + 4));
  return new TextDecoder('utf-8', { fatal: true, ignoreBOM: true }).decode(buffer);
}

// Validate the whole document, retaining only offsets. Never coerce numbers.
function scan(text, index) {
  let p = 0, budget = 5_000_000, count, start, end;
  const space = /[ \r\n\t]*/y;
  const atom = /null|true|false|-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?/y;
  function peek() {
    space.lastIndex = p;
    space.test(text);
    p = space.lastIndex;
    return text[p];
  }
  function string() {
    const from = p;
    requireValid(text[p++] === '"');
    while (p < text.length) {
      const c = text[p++];
      if (c === '\\') p++;
      else if (c === '"') {
        const s = JSON.parse(text.slice(from, p));
        requireValid(s.isWellFormed());
        return s;
      }
    }
    throw new Error('string');
  }
  function value(depth, campaigns = false, target = false) {
    requireValid(--budget >= 0);
    const c = peek();
    if (campaigns) requireValid(c === '[');
    if (!depth || target) requireValid(c === '{');
    if (c === '"') return string();
    if (c !== '[' && c !== '{') {
      atom.lastIndex = p;
      requireValid(atom.test(text) && atom.lastIndex - p <= 4096);
      p = atom.lastIndex;
      return;
    }
    requireValid(depth < 128);
    p++;
    const keys = c === '{' ? new Set() : null, close = keys ? '}' : ']';
    let n = 0;
    if (peek() !== close) for (;;) {
      peek();
      if (keys) {
        const key = string();
        requireValid(!keys.has(key) && peek() === ':');
        keys.add(key);
        p++;
        value(depth + 1, depth === 0 && key === 'campaigns');
      } else {
        const selected = campaigns && n === index;
        if (selected) start = p;
        value(depth + 1, false, selected);
        if (selected) end = p;
      }
      n++;
      if (peek() === close) break;
      requireValid(text[p++] === ',');
    }
    p++;
    if (target) requireValid(n > 0);
    if (campaigns) count = n;
  }
  value(0);
  requireValid(peek() === undefined && count <= 10000);
  if (index !== undefined) requireValid(index < count && end > start);
  return { count, start, end, text };
}

export function validateFormat(input) {
  return guarded(() => { scan(unpack(input)); return true; });
}

// Serialized components and progress markers are JSON inside strings. Apply the
// same duplicate-key, size and nesting checks before JSON.parse loses evidence.
export function validateObject(text) {
  return guarded(() => {
    requireValid(typeof text === 'string' && text.length <= expanded);
    const wrapped = scan('{"campaigns":[' + text + ']}', 0);
    requireValid(wrapped.count === 1);
    return true;
  });
}

// External attestations, not authentication. Request and proof must agree;
// array index and native slot are distinct coordinates, neither inferred.
function verify(request, proof, purpose) {
  const { context, nativeSlot, index, mappingId, operationId, backupId, originalSourceId, originalSha256 } = request;
  const id = s => typeof s === 'string' && s.length > 0 && s.trim() === s;
  requireValid(id(context) && id(mappingId) && Number.isSafeInteger(nativeSlot) && nativeSlot >= 0 &&
    Number.isSafeInteger(index) && index >= 0 && index < 10000 && request.uiSlot === 1 &&
    proof.uiSlot === 1 && proof.verified === true && proof.occupied === true && proof.purpose === purpose &&
    proof.context === context && proof.mappingId === mappingId && proof.nativeSlot === nativeSlot &&
    proof.index === index && id(proof.sourceId));
  requireValid(id(operationId) && id(backupId) && id(originalSourceId) &&
    typeof originalSha256 === 'string' && /^[a-f0-9]{64}$/.test(originalSha256) &&
    proof.operationId === operationId && proof.backupId === backupId &&
    proof.originalSourceId === originalSourceId && proof.originalSha256 === originalSha256);
  const digest = proof.entrySha256;
  requireValid(typeof digest === 'string' && /^[a-f0-9]{64}$/.test(digest));
  if (purpose === 'original') requireValid(proof.sourceId === originalSourceId && digest === originalSha256);
  const scope = JSON.stringify([context, nativeSlot, index, mappingId, operationId, backupId,
    originalSourceId, originalSha256]);
  return { index, scope, digest };
}

function checked(input, binding) {
  const doc = scan(unpack(input), binding.index);
  const entry = doc.text.slice(doc.start, doc.end);
  requireValid(hash(entry) === binding.digest);
  return { ...doc, entry };
}

export function backup(input, request, proof) {
  return guarded(() => {
    const binding = verify(request, proof, 'original');
    const { entry, count } = checked(input, binding);
    const handle = Object.freeze(Object.create(null));
    // Copy the slice so the handle cannot retain the shared document.
    backups.set(handle, { ...binding, count, bytes: Buffer.from(entry) });
    return handle;
  });
}

// Pin the independently observed commit once, not the later recovery input.
export function linkCommit(committed, handle, request, receipt) {
  return guarded(() => {
    const binding = verify(request, receipt, 'committed');
    const saved = backups.get(handle);
    requireValid(saved && saved.scope === binding.scope && saved.digest !== binding.digest);
    requireValid(checked(committed, binding).count === saved.count && !saved.committedDigest);
    saved.committedDigest = binding.digest;
  });
}

export function restore(current, handle, request, expected) {
  return guarded(() => {
    const binding = verify(request, expected, 'expected-current');
    const saved = backups.get(handle);
    requireValid(saved && saved.scope === binding.scope && saved.committedDigest === binding.digest);
    const { text, start, end, count } = checked(current, binding);
    requireValid(count === saved.count && hash(saved.bytes) === saved.digest);
    const merged = text.slice(0, start) + saved.bytes.toString() + text.slice(end);
    requireValid(Buffer.byteLength(merged) <= expanded);
    const result = gzipSync(merged);
    requireValid(checked(result, saved).text === merged);
    requireValid(backups.delete(handle));
    return result;
  });
}
