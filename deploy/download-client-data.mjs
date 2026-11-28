// Crystal client data downloader.
// Mirrors what the built-in launcher does (Client/Forms/AMain.cs), but with
// parallel downloads, retries and progress output suitable for unattended use.
//
// Usage: node deploy/download-client-data.mjs <targetDir> [concurrency]
//
// After it finishes, run the companion PowerShell snippet to restore exact
// 100ns file timestamps, otherwise the launcher will re-download files whose
// timestamps do not match the patch list.

import fs from "node:fs";
import fsp from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import zlib from "node:zlib";
import { Readable } from "node:stream";
import { pipeline } from "node:stream/promises";

const HOST = process.env.CRYSTAL_PATCH_HOST ?? "http://mirfiles.com/mir2/cmir/patch/";
const LIST = "PList.gz";
const target = path.resolve(process.argv[2] ?? ".");
const concurrency = Math.max(1, Number(process.argv[3] ?? 8));
const timesFile = path.join(os.tmpdir(), "crystal-client-times.json");
const stateFile = path.join(os.tmpdir(), "crystal-client-state.json");

const EPOCH_TICKS = 62135596800000n; // ticks between 0001-01-01 and 1970-01-01 (ms * 10000)

function parseList(buf) {
  let off = 0;
  const count = buf.readInt32LE(off);
  off += 4;
  const entries = [];
  for (let i = 0; i < count; i++) {
    let len = 0;
    let shift = 0;
    let byte;
    do {
      byte = buf[off++];
      len |= (byte & 0x7f) << shift;
      shift += 7;
    } while (byte & 0x80);
    const name = buf.subarray(off, off + len).toString("utf8");
    off += len;
    const length = buf.readInt32LE(off);
    off += 4;
    const compressed = buf.readInt32LE(off);
    off += 4;
    const creation = buf.readBigInt64LE(off);
    off += 8;
    entries.push({ name, length, compressed, creation });
  }
  return entries;
}

// Patch timestamps are the raw .NET DateTime ticks the launcher restores with
// File.SetLastWriteTime; compared against a file's write time they line up with
// the ticks interpreted as UTC (verified against Windows file times).
function wallClockMs(creation) {
  const ticks = BigInt.asUintN(64, creation) & 0x3fffffffffffffffn;
  return Number(ticks / 10000n) - Number(EPOCH_TICKS);
}

function size(n) {
  return n >= 1024 ** 3 ? `${(n / 1024 ** 3).toFixed(2)} GB` : `${(n / 1024 ** 2).toFixed(1)} MB`;
}

async function withRetry(fn, attempts = 4) {
  let lastError;
  for (let i = 1; i <= attempts; i++) {
    try {
      return await fn();
    } catch (error) {
      lastError = error;
      if (i < attempts) await new Promise((r) => setTimeout(r, 2000 * i));
    }
  }
  throw lastError;
}

async function download(entry) {
  const rel = entry.name.replaceAll("\\", "/");
  const gzipped = entry.compressed > 0 && entry.compressed !== entry.length;
  const url = HOST + rel + (gzipped ? ".gz" : "");
  const dest = path.join(target, ...rel.split("/"));
  const tmp = dest + ".part";
  await fsp.mkdir(path.dirname(dest), { recursive: true });
  await fsp.rm(tmp, { force: true });

  const response = await fetch(url, { redirect: "follow" });
  if (!response.ok) throw new Error(`HTTP ${response.status} ${response.statusText}`);
  let stream = Readable.fromWeb(response.body);
  if (gzipped) stream = stream.pipe(zlib.createGunzip());
  await pipeline(stream, fs.createWriteStream(tmp));

  const stat = await fsp.stat(tmp);
  if (stat.size !== entry.length) throw new Error(`size mismatch: got ${stat.size}, want ${entry.length}`);
  await fsp.rename(tmp, dest);
}

const started = Date.now();
const response = await fetch(HOST + LIST, { redirect: "follow" });
if (!response.ok) {
  const hint = response.status === 403
    ? " The mirror is behind Cloudflare and rejects direct connections; set HTTP_PROXY/HTTPS_PROXY (Node 24 needs NODE_USE_ENV_PROXY=1) and retry."
    : "";
  throw new Error(`PList download failed: HTTP ${response.status}.${hint}`);
}
const entries = parseList(Buffer.from(await response.arrayBuffer()));
console.log(`patch list: ${entries.length} files, ${size(entries.reduce((a, e) => a + e.length, 0))} -> ${target}`);

const todo = [];
let skipped = 0;
let existingBytes = 0;
for (const entry of entries) {
  const dest = path.join(target, ...entry.name.replaceAll("\\", "/").split("/"));
  let stat;
  try {
    stat = await fsp.stat(dest);
  } catch {
    todo.push(entry);
    continue;
  }
  if (stat.size === entry.length && Math.abs(stat.mtimeMs - wallClockMs(entry.creation)) < 2000) {
    skipped++;
    existingBytes += entry.length;
  } else {
    todo.push(entry);
  }
}
console.log(`already present: ${skipped} files; to download: ${todo.length} files, ${size(todo.reduce((a, e) => a + e.length, 0))}`);

const total = todo.reduce((a, e) => a + e.length, 0);
let next = 0;
let doneFiles = 0;
let doneBytes = 0;
const failures = [];

function report(final = false) {
  const elapsed = (Date.now() - started) / 1000;
  const speed = doneBytes / Math.max(elapsed, 1);
  const eta = speed > 0 ? (total - doneBytes) / speed : 0;
  const line = `[${new Date().toISOString().slice(11, 19)}] ${doneFiles + skipped}/${entries.length} files, ` +
    `${size(doneBytes)} / ${size(total)}, ${(speed / 1024 ** 2).toFixed(2)} MB/s` +
    (final ? "" : `, ETA ${Math.ceil(eta / 60)} min`) +
    (failures.length ? `, failed: ${failures.length}` : "");
  console.log(line);
  fs.writeFileSync(stateFile, JSON.stringify({ doneFiles, skipped, doneBytes, total, failures: failures.length, updatedAt: Date.now() }));
}

async function worker() {
  for (;;) {
    const index = next++;
    if (index >= todo.length) return;
    const entry = todo[index];
    try {
      await withRetry(() => download(entry));
      doneFiles++;
      doneBytes += entry.length;
    } catch (error) {
      failures.push({ name: entry.name, error: String(error) });
    }
  }
}

const timer = setInterval(() => report(), 5000);
await Promise.all(Array.from({ length: concurrency }, () => worker()));
clearInterval(timer);
report(true);

const times = entries.map((entry) => ({
  p: path.join(target, ...entry.name.replaceAll("\\", "/").split("/")),
  t: entry.creation.toString(),
}));
fs.writeFileSync(timesFile, JSON.stringify(times));
console.log(`times manifest: ${timesFile}`);

if (failures.length) {
  const failuresFile = path.join(os.tmpdir(), "crystal-client-failures.json");
  fs.writeFileSync(failuresFile, JSON.stringify(failures, null, 2));
  console.log(`${failures.length} files failed, see ${failuresFile}`);
  process.exit(1);
}
console.log("done");
