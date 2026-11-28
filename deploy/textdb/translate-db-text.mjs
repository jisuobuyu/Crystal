// Translates Server.MirDB user-visible text (item tooltips, quest task messages,
// conquest names) exported by deploy/textdb/TextDbTool into a mapping JSON that
// apply-text consumes.
//
// Scripts the text in place in the DB file, keeps tooltip line structure so the
// client tooltip layout stays close to the original.
//
// Usage (proxy env makes Google reachable):
//   node deploy/textdb/translate-db-text.mjs [--dry-run] [--limit N]
//
// Inputs : deploy/textdb/db-text-export.json
//          deploy/dbtool/zhcn-name-mapping.json (English->Chinese entity names)
//          deploy/work-text/mapnames.json        (English->Chinese map titles)
//          deploy/textdb/db-text-overrides.json  (optional manual overrides, original -> Chinese)
// Outputs: deploy/textdb/db-text-mapping.json
//          deploy/textdb/db-text-translation-report.json
//          deploy/textdb/translation-cache-db-text.json (resumable, paragraph keyed)

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(here, "..", "..");
const args = process.argv.slice(2);
const getArg = (name, fallback) => {
  const i = args.indexOf("--" + name);
  return i >= 0 && i + 1 < args.length && !args[i + 1].startsWith("--") ? args[i + 1] : fallback;
};
const dryRun = args.includes("--dry-run");
const limit = getArg("limit") ? Number(getArg("limit")) : 0;

const exportPath = path.resolve(getArg("export", path.join(here, "db-text-export.json")));
const mappingOut = path.resolve(getArg("mapping-out", path.join(here, "db-text-mapping.json")));
const reportOut = path.resolve(getArg("report-out", path.join(here, "db-text-translation-report.json")));
const cacheFile = path.resolve(getArg("cache", path.join(here, "translation-cache-db-text.json")));
const nameMappingPath = path.resolve(getArg("names", path.join(repo, "deploy", "dbtool", "zhcn-name-mapping.json")));
const mapNamesPath = path.resolve(getArg("map-names", path.join(repo, "deploy", "work-text", "mapnames.json")));
const overridesPath = path.resolve(getArg("overrides", path.join(here, "db-text-overrides.json")));

const API = "https://clients5.google.com/translate_a/t?client=dict-chrome-ex&sl=en&tl=zh-CN";
const CJK = /[\u3400-\u9fff]/;
const escRe = (s) => s.replace(/[.*+?^\${}()|[\]\\]/g, "\\$&");

const exportData = JSON.parse(fs.readFileSync(exportPath, "utf8"));
const nameMapping = JSON.parse(fs.readFileSync(nameMappingPath, "utf8"));
const mapNames = JSON.parse(fs.readFileSync(mapNamesPath, "utf8"));
const overrides = fs.existsSync(overridesPath) ? JSON.parse(fs.readFileSync(overridesPath, "utf8")) : {};
const cache = fs.existsSync(cacheFile) ? new Map(Object.entries(JSON.parse(fs.readFileSync(cacheFile, "utf8")))) : new Map();

// ---------------------------------------------------------------------------
// substitution dictionary: English proper names / game terms -> Chinese,
// replaced by placeholder tokens before machine translation, restored after.
// ---------------------------------------------------------------------------
const subs = new Map();
const addSub = (en, zh) => {
  if (!en || !zh) return;
  en = String(en).trim();
  zh = String(zh).trim();
  if (en.length < 3 || !CJK.test(zh)) return;
  if (en.toLowerCase() === zh.toLowerCase()) return;
  if (!subs.has(en)) subs.set(en, zh);
};

for (const kind of ["items", "monsters", "npcs"]) {
  for (const rec of nameMapping[kind] ?? []) {
    addSub(rec.from, rec.to);
    if (rec.from.includes("_") && rec.to.includes("_")) {
      const fromParts = rec.from.split("_");
      const toParts = rec.to.split("_");
      if (fromParts.length === toParts.length) {
        for (let i = 0; i < fromParts.length; i++) addSub(fromParts[i], toParts[i]);
      }
    }
  }
}
for (const idx of Object.keys(mapNames.en ?? {})) addSub(mapNames.en[idx], mapNames.zh?.[idx]);

for (const [en, zh] of Object.entries({
  Taoist: "道士",
  Taoists: "道士",
  "Taoist spells": "道士技能",
  "Taoists resurrection spell": "道士复活术",
  "Soul Magic": "道术",
  "Destruction Power": "物攻",
  "Magical Power": "魔攻",
  "Soul Power": "道攻",
  "Destruction": "破坏",
  "Magical": "魔法",
  "Soul": "道术",
  "Mana": "法力",
  "Mysterious Scroll": "神秘卷轴",
  "Mysterious Stone": "神秘石",
  "Mysterious potion": "神秘药水",
  "Ancient Horn": "古代号角",
  MongchonWall: "盟重土城",
  Mongchon: "盟重",
  BichonWall: "比奇城",
  BichonDeadMines: "比奇矿洞",
  SerpentDeadMine: "蛇谷矿洞",
  InsectCave: "虫洞",
  TreePath: "林间小道",
  TaoVillage: "道馆",
  BorderVillage: "边境村",
  WasteLand: "荒原",
  BichWall: "比奇城",
  BichonExaminer: "比奇考官",
  MasterShok: "师傅肖克",
  SubjagationManager: "讨伐管理员",
  GameShop: "游戏商城",
  GT: "行会领地",
  Premium: "高级",
  Creature: "灵兽",
  creatures: "灵兽",
  Beast: "野兽",
  safezone: "安全区",
  "Guild's Home": "行会之家",
  BagWeight: "背包负重",
  DropRate: "爆率",
  AttackSpeed: "攻击速度",
  "Premium Dungeon": "高级地牢",
  "Fishing Rod": "鱼竿",
  Inventory: "背包",
  "A.Speed": "攻击速度",
  "MaxHP": "最大生命",
  "MaxMP": "最大法力",
  WonderStrength: "奇迹强度",
  BoxStrength: "宝箱强度",
  "Taoist spells": "道士技能",
  "Taoists resurrection spell": "道士复活术",
})) addSub(en, zh);

const subKeys = [...subs.keys()].sort((a, b) => b.length - a.length);
const subRe = subKeys.length
  ? new RegExp("(?<![A-Za-z0-9_])(" + subKeys.map(escRe).join("|") + ")(?![A-Za-z0-9_])", "g")
  : null;
console.log("substitution keys=" + subKeys.length);

const TYPO_FIXES = [
  [/\bDuratiuon\b/gi, "Duration"],
  [/\bMinuets\b/gi, "Minutes"],
  [/\bUseage\b/gi, "Usage"],
  [/\bRessurection\b/gi, "Resurrection"],
  [/\bfom\b/g, "from"],
  [/\bables you to\b/gi, "allows you to"],
  [/\bindentical\b/gi, "identical"],
  [/\baffects\b/gi, "effects"],
  [/\bcasters\b/gi, "caster's"],
  [/\bweakness's\b/gi, "weaknesses"],
];

function substitute(text) {
  const found = [];
  if (!subRe) return { text, found };
  const replaced = text.replace(subRe, (match) => {
    const zh = subs.get(match);
    if (!zh) return match;
    const token = "ZQX" + found.length + "QXZ";
    found.push(zh);
    return token;
  });
  return { text: replaced, found };
}

function restore(text, found) {
  let out = text;
  for (let i = 0; i < found.length; i++) out = out.split("ZQX" + i + "QXZ").join(found[i]);
  return out;
}

const CJK_OR_PUNCT = "[\\u3400-\\u9fff\\uff0c\\u3002\\u3001\\uff01\\uff1f\\uff1a\\uff1b\\uff08\\uff09\\u201c\\u201d\\u300a\\u300b]";
function tidyCjk(s) {
  s = s.replace(new RegExp("(" + CJK_OR_PUNCT + ") +(?=[\\u3400-\\u9fff])", "g"), "$1");
  s = s.replace(new RegExp("(?<=[\\u3400-\\u9fff]) +(?=" + CJK_OR_PUNCT + ")", "g"), "");
  return s;
}

const POST_FIXES = [
  [/\bGameShop\b/g, "游戏商城"],
  [/\bAMC\b/g, "魔法防御"],
  [/\bMaxHP\b/g, "最大生命"],
  [/\bMaxMP\b/g, "最大法力"],
  [/\bEXP\b/g, "经验"],
  [/\bGT\b/g, "行会领地"],
];
function applyPostFixes(s) {
  let out = s;
  for (const [re, rep] of POST_FIXES) out = out.replace(re, rep);
  out = out.replace(/\s+([，。！？；：、）】》”])/g, "$1");
  out = out.replace(/([，。！？；：、（【《“])\s+/g, "$1");
  out = out.replace(/^(\s*)[-:•*] +/gm, "$1-");
  out = out.replace(/ ([+\-])\s*(?=\d)/g, " $1");
  return out.trim();
}

// ---------------------------------------------------------------------------
// newline-preserving segmentation: a paragraph is one or more lines that have
// to be translated together (a sentence manually wrapped across lines).
// ---------------------------------------------------------------------------
const isBullet = (s) => /^\s*[-:•*]/.test(s);
const endsSentence = (s) => /[.?!:;%)\]\d]\s*$/.test(s);

function segment(text) {
  const sep = text.includes("\r\n") ? "\r\n" : "\n";
  const lines = text.split(/\r\n|\n/);
  const groups = [];
  let cur = null;
  const close = () => { if (cur) { groups.push(cur); cur = null; } };
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i];
    if (!line.trim()) { close(); groups.push({ kind: "blank" }); continue; }
    const prev = cur ? cur.lines[cur.lines.length - 1] : null;
    if (cur && (isBullet(line) || endsSentence(prev))) close();
    if (!cur) cur = { kind: "text", lines: [], raw: [] };
    cur.lines.push(line);
    cur.raw.push(line.trim());
  }
  close();
  return { sep, lineCount: lines.length, groups };
}

function joinGroup(group) { return group.raw.join(" "); }

function splitChinese(zh, n) {
  if (n <= 1) return [zh];
  const total = zh.length;
  const punct = /[，。、；：！？,;]/;
  const parts = [];
  let start = 0;
  for (let k = 1; k < n; k++) {
    const target = Math.round((total * k) / n);
    let best = -1;
    for (let d = 0; d <= 10 && best < 0; d++) {
      for (const pos of [target + d, target - d]) {
        if (pos > start + 1 && pos < total && (punct.test(zh[pos - 1]) || zh[pos - 1] === " ")) { best = pos; break; }
      }
    }
    if (best < 0) {
      best = Math.max(start + 1, Math.min(total - 1, target));
      while (best < total - 1 && /[的地得了个着过吗呢吧啊]/.test(zh[best])) best++;
    }
    parts.push(zh.slice(start, best).trim());
    start = best;
  }
  parts.push(zh.slice(start).trim());
  return parts.length === n ? parts : [zh];
}

// ---------------------------------------------------------------------------
// special cases
// ---------------------------------------------------------------------------
const costumeIndexes = new Set([
  ...Array.from({ length: 28 }, (_, i) => 1083 + i),
  1350, 1351, 1352, 1353, 1354, 1355, 1356, 1357, 1358, 1359, 1360,
]);
const itemNames = new Map((nameMapping.items ?? []).map((r) => [r.i, r.to]));

function specialTranslation(entry) {
  if (entry.kind === "item" && costumeIndexes.has(entry.index)) {
    const name = itemNames.get(entry.index);
    if (name && CJK.test(name)) return name;
  }
  if (entry.text === "wont") return "无说明";
  if (entry.kind === "conquest" && entry.text === "Sabuk Wall") return "沙巴克城墙";
  if (overrides[entry.text] !== undefined) return overrides[entry.text];
  return null;
}

// ---------------------------------------------------------------------------
// work out which paragraphs have to be translated
// ---------------------------------------------------------------------------
const entries = exportData.texts;
const workByOriginal = new Map(); // original text -> {sep, lineCount, groups:[{group, paragraph}]}
const paragraphSet = new Set();
for (const entry of entries) {
  if (specialTranslation(entry) !== null) continue;
  if (workByOriginal.has(entry.text)) continue;
  const seg = segment(entry.text);
  for (const group of seg.groups) {
    if (group.kind !== "text") continue;
    group.paragraph = joinGroup(group);
    paragraphSet.add(group.paragraph);
  }
  workByOriginal.set(entry.text, seg);
}

const paragraphs = [...paragraphSet];
const pending = paragraphs.filter((p) => !(cache.has(p) && CJK.test(cache.get(p))));
console.log("entries=" + entries.length + " uniqueTexts=" + workByOriginal.size + " paragraphs=" + paragraphs.length + " pending=" + pending.length);
if (dryRun) {
  for (const t of pending.slice(0, 20)) console.log("  " + JSON.stringify(t));
  process.exit(0);
}

function makeChunks(list) {
  const chunks = [];
  let cur = [], size = 0;
  for (const text of list) {
    const len = encodeURIComponent(text).length + 4;
    if (cur.length >= 20 || size + len > 3500) { chunks.push(cur); cur = []; size = 0; }
    cur.push(text); size += len;
  }
  if (cur.length) chunks.push(cur);
  return chunks;
}

async function translateMany(texts) {
  const url = API + texts.map((t) => "&q=" + encodeURIComponent(t)).join("");
  for (let attempt = 1; attempt <= 5; attempt++) {
    try {
      const res = await fetch(url, { headers: { "User-Agent": "Mozilla/5.0" }, signal: AbortSignal.timeout(30000) });
      if (!res.ok) throw new Error("HTTP " + res.status);
      const json = await res.json();
      if (!Array.isArray(json) || json.length !== texts.length) throw new Error("shape " + JSON.stringify(json).slice(0, 120));
      return json;
    } catch (e) {
      if (attempt === 5) throw e;
      await new Promise((r) => setTimeout(r, 800 * attempt));
    }
  }
}

function prepare(paragraph) {
  let prepared = paragraph;
  for (const [re, rep] of TYPO_FIXES) prepared = prepared.replace(re, rep);
  return substitute(prepared);
}

const failures = [];
const chunks = makeChunks(pending);
let done = 0;
for (const chunk of chunks) {
  const jobs = chunk.map((p) => ({ paragraph: p, ...prepare(p) }));
  try {
    const results = await translateMany(jobs.map((j) => j.text));
    for (let i = 0; i < jobs.length; i++) {
      let out = applyPostFixes(tidyCjk(restore(results[i], jobs[i].found)));
      cache.set(jobs[i].paragraph, out);
    }
  } catch (e) {
    console.log("chunk failed, retrying one by one:", String(e).slice(0, 120));
    for (const job of jobs) {
      try {
        const out = await translateMany([job.text]);
        cache.set(job.paragraph, applyPostFixes(tidyCjk(restore(out[0], job.found))));
      } catch (err) { failures.push(job.paragraph); }
      await new Promise((r) => setTimeout(r, 150));
    }
  }
  done++;
  fs.writeFileSync(cacheFile, JSON.stringify(Object.fromEntries(cache), null, 1));
  console.log("chunks " + done + "/" + chunks.length + " cache=" + cache.size);
  await new Promise((r) => setTimeout(r, 150));
}

// ---------------------------------------------------------------------------
// assemble translations per original text and build mapping + report
// ---------------------------------------------------------------------------
const allowedLatin = new Set(["PK", "GT", "HP", "MP", "EXP", "GM", "ID", "VIP", "AC", "AMC", "DC", "MC", "SC", "OK", "M", "F", "Q", "X", "Z"]);
const report = { entries: entries.length, fromSpecial: 0, failed: [], flagged: [], missingParagraphs: [] };
const mapping = { entries: [] };

function pick(e) { return { kind: e.kind, index: e.index, field: e.field, text: e.text }; }

for (const entry of entries) {
  const special = specialTranslation(entry);
  let to;
  if (special !== null) { to = special; report.fromSpecial++; }
  else {
    const seg = workByOriginal.get(entry.text);
    const outLines = [];
    let ok = true;
    for (const group of seg.groups) {
      if (group.kind === "blank") { outLines.push(""); continue; }
      const zh = cache.get(group.paragraph);
      if (!zh) { ok = false; report.missingParagraphs.push(group.paragraph); break; }
      if (group.lines.length === 1) outLines.push(zh);
      else outLines.push(...splitChinese(zh, group.lines.length));
    }
    if (!ok) { report.failed.push(pick(entry)); continue; }
    to = outLines.join(seg.sep);
  }
  if (!CJK.test(to)) report.flagged.push({ reason: "no-cjk", ...pick(entry), to });
  const latinWords = (to.match(/[A-Za-z]{2,}/g) ?? []).filter((w) => !allowedLatin.has(w));
  if (latinWords.length) report.flagged.push({ reason: "latin:" + latinWords.join(","), ...pick(entry), to });
  mapping.entries.push({ kind: entry.kind, index: entry.index, field: entry.field, from: entry.text, to });
  report.translated = (report.translated ?? 0) + 1;
}

fs.writeFileSync(cacheFile, JSON.stringify(Object.fromEntries(cache), null, 1));
fs.writeFileSync(mappingOut, JSON.stringify(mapping, null, 1));
fs.writeFileSync(reportOut, JSON.stringify(report, null, 1));
console.log("mapping=" + mapping.entries.length + " -> " + mappingOut);
console.log("fromSpecial=" + report.fromSpecial + " failed=" + report.failed.length + " flagged=" + report.flagged.length);
for (const f of report.flagged.slice(0, 40)) console.log("  FLAG", JSON.stringify(f));
