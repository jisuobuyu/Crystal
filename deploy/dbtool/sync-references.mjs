// Replaces English item/monster/NPC names with translated names inside text
// files (Envir scripts, drop files, goods lists, recipes, Configs, ...).
// Matching is a single alternation regex (longest name first, whole token,
// case-insensitive), so a run over thousands of files stays fast.
//
// Usage:
//   node sync-references.mjs --envir <dir> --mapping <file> [--dry-run] [--rename-dir <dir>]

import fs from "node:fs";
import path from "node:path";

function getArg(name, fallback) {
  const i = process.argv.indexOf("--" + name);
  return i >= 0 && i + 1 < process.argv.length && !process.argv[i + 1].startsWith("--") ? process.argv[i + 1] : fallback;
}

const rootDir = path.resolve(getArg("envir", "Build/Server/Release/Envir"));
const mappingPath = path.resolve(getArg("mapping", ""));
const renameDir = getArg("rename-dir", "") ? path.resolve(getArg("rename-dir", "")) : null;
const dryRun = process.argv.includes("--dry-run");

const raw = JSON.parse(fs.readFileSync(mappingPath, "utf8"));
const entries = Array.isArray(raw) ? raw : Object.values(raw).flat();
const seen = new Set();
const pairs = entries
  .filter((e) => e && e.from && e.to && e.from !== e.to)
  .sort((a, b) => b.from.length - a.from.length)
  .filter((e) => {
    const key = e.from.toLowerCase();
    if (seen.has(key)) return false;
    seen.add(key);
    return true;
  });

const lookup = new Map(pairs.map((p) => [p.from.toLowerCase(), p.to]));
const pattern = pairs.map((p) => p.from.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")).join("|");
const re = new RegExp(`(?<![A-Za-z0-9_])(?:${pattern})(?![A-Za-z0-9_])`, "gi");
console.log(`pairs=${pairs.length} pattern=${pattern.length} chars`);

const textExt = new Set([".txt", ".ini", ".info", ".xml", ".json", ".csv", ".md", ".cfg"]);
const files = [];
function walk(dir, collect) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) walk(full, collect);
    else collect.push(full);
  }
}
walk(rootDir, files);
const textFiles = files.filter((f) => textExt.has(path.extname(f).toLowerCase()));

const counts = new Map();
let changedFiles = 0;
for (const file of textFiles) {
  const buffer = fs.readFileSync(file);
  if (buffer.length >= 2 && buffer[0] === 0xff && buffer[1] === 0xfe) continue;
  const original = buffer.toString("utf8");
  const text = original.replace(re, (m) => {
    const to = lookup.get(m.toLowerCase());
    if (!to) return m;
    counts.set(to, (counts.get(to) || 0) + 1);
    return to;
  });
  if (text !== original) {
    changedFiles++;
    if (!dryRun) fs.writeFileSync(file, Buffer.from(text, "utf8"));
  }
}
console.log(`textFiles=${textFiles.length} changedFiles=${changedFiles} dryRun=${dryRun}`);

let renamed = 0, collisions = 0, unchanged = 0;
if (renameDir) {
  const all = [];
  walk(renameDir, all);
  for (const file of all) {
    const ext = path.extname(file);
    const base = path.basename(file, ext);
    const to = lookup.get(base.toLowerCase());
    if (!to) continue;
    if (to === base) { unchanged++; continue; }
    const target = path.join(path.dirname(file), to + ext);
    if (fs.existsSync(target)) { collisions++; console.log(`collision: ${file} -> ${target}`); continue; }
    if (!dryRun) fs.renameSync(file, target);
    renamed++;
  }
  console.log(`renamed files=${renamed} unchanged=${unchanged} collisions=${collisions} in ${renameDir}`);
}

const total = [...counts.values()].reduce((a, b) => a + b, 0);
const top = [...counts.entries()].sort((a, b) => b[1] - a[1]).slice(0, 10);
console.log(`replacements=${total}`);
for (const [to, n] of top) console.log(`  ${to}: ${n}`);
