// Translates NPC/quest/system script prose (#SAY text and quest description
// bodies) to Chinese using Google's free translate endpoints, while keeping
// script syntax intact: links <text/@page>, tags {..}, [sections], variables and
// percent placeholders are protected; incomplete/broken markup lines are left
// untouched.
//
// Usage:
//   node deploy/dbtool/translate-scripts.mjs --envir <dir> [--dry-run]
//   node deploy/dbtool/translate-scripts.mjs --envir <dir>
// Cache (resumable): deploy/dbtool/translation-cache-zh.json

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const getArg = (name, fallback) => {
  const i = args.indexOf("--" + name);
  return i >= 0 && i + 1 < args.length && !args[i + 1].startsWith("--") ? args[i + 1] : fallback;
};
const envirDir = path.resolve(getArg("envir", "Build/Server/Release/Envir"));
const dryRun = args.includes("--dry-run");
const cacheFile = path.resolve(getArg("cache", path.join(here, "translation-cache-zh.json")));
const dirs = ["NPCs", "Quests", "SystemScripts", "Events"];
const API = "https://clients5.google.com/translate_a/t?client=dict-chrome-ex&sl=en&tl=zh-CN";

const cache = fs.existsSync(cacheFile) ? new Map(Object.entries(JSON.parse(fs.readFileSync(cacheFile, "utf8")))) : new Map();
const hasCJK = (s) => /[\u3400-\u9fff]/.test(s);
const hasLatinWord = (s) => /[A-Za-z]{2,}/.test(s);
const unsafe = (s) => /[<>{}[\]\\]/.test(s);

const files = [];
for (const dir of dirs) {
  const root = path.join(envirDir, dir);
  if (!fs.existsSync(root)) continue;
  const walk = (d) => {
    for (const e of fs.readdirSync(d, { withFileTypes: true })) {
      const p = path.join(d, e.name);
      if (e.isDirectory()) walk(p);
      else if (p.toLowerCase().endsWith(".txt")) files.push(p);
    }
  };
  walk(root);
}

const QUEST_TEXT_SECTIONS = new Set(["[@DESCRIPTION]", "[@TASKDESCRIPTION]", "[@RETURNDESCRIPTION]", "[@COMPLETION]"]);

function classify(file, lines) {
  const rel = path.relative(envirDir, file).replace(/\\/g, "/");
  const isQuest = rel.startsWith("Quests/");
  const result = [];
  let inSay = false;
  let inQuestSection = false;
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i];
    const trimmed = line.trim();
    if (isQuest) {
      if (trimmed.startsWith("[@")) inQuestSection = QUEST_TEXT_SECTIONS.has(trimmed.toUpperCase());
      else if (inQuestSection && trimmed && !trimmed.startsWith(";") && hasLatinWord(trimmed)) result.push(i);
      continue;
    }
    if (/^#\s*SAY/i.test(trimmed) || /^#ELSESAY/i.test(trimmed) || /^#ELSE\s+SAY/i.test(trimmed)) { inSay = true; continue; }
    if (trimmed.startsWith("#") || trimmed.startsWith("[") || trimmed.startsWith(";")) { inSay = false; continue; }
    if (inSay && trimmed && hasLatinWord(trimmed)) result.push(i);
  }
  return result;
}

// tokens: {} tags, [] headers, <link/@page>, variables, percent placeholders
const TOKEN_RE = /(\{[^{}]*\}|\[[^\[\]]*\]|<[^<>]*>|\$[A-Za-z_][A-Za-z0-9_]*|%[sd])/g;
function splitLink(token) {
  const m = token.match(/^<([\s\S]*?)(\/@[^<>]*)?>$/);
  if (!m || m[1] === undefined) return null;
  return { display: m[1], target: m[2] ?? "" };
}

function makeSegments(line) {
  const leading = line.match(/^\s*/)[0];
  const body = line.slice(leading.length);
  const trailing = body.match(/\s*$/)[0];
  const core = body.slice(0, body.length - trailing.length);
  const segments = [];
  let last = 0;
  const pushText = (text) => { if (text) segments.push({ type: "text", text }); };
  core.replace(TOKEN_RE, (match, _g, offset) => {
    pushText(core.slice(last, offset));
    segments.push({ type: "token", text: match });
    last = offset + match.length;
    return match;
  });
  pushText(core.slice(last));
  return { leading, trailing, segments };
}

function innerSegments(display) {
  const segments = [];
  let last = 0;
  display.replace(TOKEN_RE, (match, _g, offset) => {
    const between = display.slice(last, offset);
    if (between) segments.push({ type: "text", text: between });
    segments.push({ type: "token", text: match });
    last = offset + match.length;
    return match;
  });
  const rest = display.slice(last);
  if (rest) segments.push({ type: "text", text: rest });
  return segments;
}

function collectTexts(segments, out) {
  for (const seg of segments) {
    if (seg.type === "text") {
      if (hasLatinWord(seg.text) && !unsafe(seg.text)) out.push(seg.text.trim());
      continue;
    }
    const token = seg.text;
    if (token.startsWith("<")) {
      const link = splitLink(token);
      if (!link) continue;
      const inner = innerSegments(link.display);
      seg.link = link;
      seg.inner = inner;
      collectTexts(inner, out);
    }
  }
  return out;
}

function renderSegments(segments, translate) {
  return segments.map((seg) => {
    if (seg.type === "text") {
      if (!hasLatinWord(seg.text) || unsafe(seg.text)) return seg.text;
      const leading = seg.text.match(/^\s*/)[0];
      const trailing = seg.text.match(/\s*$/)[0];
      const core = seg.text.slice(leading.length, seg.text.length - trailing.length);
      return leading + translate(core) + trailing;
    }
    if (seg.link) {
      const display = renderSegments(seg.inner, translate);
      return "<" + display + seg.link.target + ">";
    }
    return seg.text;
  }).join("");
}

const fileWork = [];
const pending = new Set();
for (const file of files) {
  const buffer = fs.readFileSync(file);
  if (buffer.length >= 2 && buffer[0] === 0xff && buffer[1] === 0xfe) continue;
  const text = buffer.toString("utf8");
  const eol = text.includes("\r\n") ? "\r\n" : "\n";
  const lines = text.split(/\r?\n/);
  const indexes = classify(file, lines);
  if (!indexes.length) continue;
  const work = [];
  for (const i of indexes) {
    const seg = makeSegments(lines[i]);
    const texts = collectTexts(seg.segments, []);
    for (const t of texts) if (!cache.has(t)) pending.add(t);
    work.push({ i, seg });
  }
  fileWork.push({ file, eol, lines, work });
}
console.log(`files=${files.length} withProse=${fileWork.length} uniquePending=${pending.size} cached=${cache.size}`);
if (dryRun) { console.log(`dry-run: ${pending.size} texts to translate`); process.exit(0); }

function estimateLength(texts) { return texts.reduce((a, t) => a + encodeURIComponent(t).length + 3, 0); }

async function translateMany(texts) {
  const url = API + texts.map((t) => "&q=" + encodeURIComponent(t)).join("");
  for (let attempt = 1; attempt <= 5; attempt++) {
    try {
      const res = await fetch(url, { headers: { "User-Agent": "Mozilla/5.0" }, signal: AbortSignal.timeout(20000) });
      if (!res.ok) throw new Error("HTTP " + res.status);
      const json = await res.json();
      if (!Array.isArray(json) || json.length !== texts.length) throw new Error(`shape ${JSON.stringify(json).slice(0, 120)}`);
      return json;
    } catch (e) {
      if (attempt === 5) throw e;
      await new Promise((r) => setTimeout(r, 700 * attempt));
    }
  }
}

const list = [...pending];
const chunks = [];
let current = [];
let size = 0;
for (const text of list) {
  const len = encodeURIComponent(text).length + 3;
  if (current.length >= 25 || size + len > 3500) { chunks.push(current); current = []; size = 0; }
  current.push(text); size += len;
}
if (current.length) chunks.push(current);
console.log(`chunks=${chunks.length}`);
let done = 0;
async function runChunk(chunk) {
  try {
    const out = await translateMany(chunk);
    for (let i = 0; i < chunk.length; i++) cache.set(chunk[i], out[i]);
  } catch (e) {
    console.log("chunk failed, falling back:", String(e).slice(0, 120));
    for (const text of chunk) {
      try {
        const out = await translateMany([text]);
        cache.set(text, out[0]);
      } catch (err) {
        console.log("FAILED:", JSON.stringify(text.slice(0, 70)));
      }
      await new Promise((r) => setTimeout(r, 120));
    }
  }
  done++;
  if (done % 2 === 0) {
    fs.writeFileSync(cacheFile, JSON.stringify(Object.fromEntries(cache), null, 1));
    console.log(`progress chunks ${done}/${chunks.length} cache=${cache.size}`);
  }
  await new Promise((r) => setTimeout(r, 250));
}
const CONCURRENCY = 1;
for (let i = 0; i < chunks.length; i += CONCURRENCY) {
  await Promise.all(chunks.slice(i, i + CONCURRENCY).map(runChunk));
}
fs.writeFileSync(cacheFile, JSON.stringify(Object.fromEntries(cache), null, 1));
console.log(`cache=${cache.size}`);

const translate = (text) => {
  const hit = cache.get(text);
  return hit && hasCJK(hit) ? hit : text;
};
let changedFiles = 0, changedLines = 0;
for (const { file, eol, lines, work } of fileWork) {
  let changed = false;
  for (const item of work) {
    const rendered = renderSegments(item.seg.segments, translate);
    const next = item.seg.leading + rendered + item.seg.trailing;
    if (next !== lines[item.i]) { lines[item.i] = next; changed = true; changedLines++; }
  }
  if (changed) { fs.writeFileSync(file, lines.join(eol)); changedFiles++; }
}
console.log(`applied changedFiles=${changedFiles} changedLines=${changedLines}`);
