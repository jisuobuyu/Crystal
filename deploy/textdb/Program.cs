using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

if (args.Length == 0)
{
    Console.Error.WriteLine("usage: TextDbTool export-text --db <serverDir> --out <file.json>");
    Console.Error.WriteLine("       TextDbTool roundtrip   --db <serverDir>");
    Console.Error.WriteLine("       TextDbTool apply-text  --db <serverDir> --mapping <file.json> [--dry-run] [--backup <file>] [--force]");
    Console.Error.WriteLine("       TextDbTool verify      --db <serverDir> --export <file.json> [--samples N]");
    return 1;
}

var command = args[0];
var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
for (var i = 1; i < args.Length; i++)
{
    var a = args[i];
    if (!a.StartsWith("--")) continue;
    var key = a[2..];
    if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) options[key] = args[++i];
    else options[key] = "true";
}

string Require(string name) => options.TryGetValue(name, out var v) ? v : throw new ArgumentException($"missing --{name}");
bool Flag(string name) => options.ContainsKey(name);

var LatinLetter = new Regex("[A-Za-z]", RegexOptions.Compiled);
var Cjk = new Regex("[\\u3400-\\u9fff]", RegexOptions.Compiled);
var MemberwiseCloneMethod = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);

var dbDir = Path.GetFullPath(Require("db"));
var dbPath = Path.Combine(dbDir, "Server.MirDB");
if (!File.Exists(dbPath))
{
    Console.Error.WriteLine($"Server.MirDB not found in {dbDir}");
    return 2;
}

var invokeDir = Directory.GetCurrentDirectory();
Directory.SetCurrentDirectory(dbDir);

var jsonOptions = new JsonSerializerOptions { WriteIndented = true, IncludeFields = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

try
{
    switch (command.ToLowerInvariant())
    {
        case "export-text": return ExportText();
        case "roundtrip": return RoundTrip();
        case "apply-text": return ApplyText();
        case "verify": return Verify();
        default:
            Console.Error.WriteLine($"unknown command: {command}");
            return 1;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine("ERROR: " + ex);
    return 99;
}

// ---------------------------------------------------------------------------
// commands
// ---------------------------------------------------------------------------

int ExportText()
{
    var outPath = Path.GetFullPath(Require("out"), invokeDir);
    var envir = LoadDatabase();
    var sections = ComputeSections(envir);
    var counts = CollectCounts(envir);
    var texts = CollectTexts(envir, counts);

    var export = new ExportFile
    {
        generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
        database = dbPath,
        dbVersion = Envir.Version,
        header = Header(envir),
        sections = sections,
        rootHash = RootHash(sections),
        counts = counts,
        texts = texts
    };
    File.WriteAllText(outPath, JsonSerializer.Serialize(export, jsonOptions));

    Console.WriteLine($"exported entries={texts.Count} -> {outPath}");
    PrintCounts(counts);
    Console.WriteLine($"rootHash={export.rootHash}");
    return 0;
}

int RoundTrip()
{
    var envir = LoadDatabase();
    var original = File.ReadAllBytes(dbPath);
    var rebuilt = BuildFullSave(envir);
    var tail = AnalyseTail(original, rebuilt, envir);
    Console.WriteLine($"originalBytes={original.Length} rebuiltBytes={rebuilt.Length} freshGTMaps={envir.GTMapList.Count}");
    Console.WriteLine($"byteIdentical={tail.ExactMatch} tailBytes={tail.TailLength} prefixMatched={tail.PrefixMatched}");
    if (!tail.PrefixMatched && !tail.ExactMatch)
    {
        Console.WriteLine("ROUNDTRIP FAIL: resave of a fresh LoadDB() does not reproduce the original file; apply-text would rewrite unrelated bytes. Abort.");
        return 3;
    }
    Console.WriteLine("ROUNDTRIP OK: all sections before the write-only GTMap tail are reproduced byte-for-byte.");
    return 0;
}

int ApplyText()
{
    var mappingPath = Path.GetFullPath(Require("mapping"), invokeDir);
    var backupOption = options.TryGetValue("backup", out var bo) ? Path.GetFullPath(bo, invokeDir) : null;
    var dryRun = Flag("dry-run");
    var force = Flag("force");
    var mapping = JsonSerializer.Deserialize<MappingFile>(File.ReadAllText(mappingPath)) ?? throw new Exception("invalid mapping file");

    var envir = LoadDatabase();
    var original = File.ReadAllBytes(dbPath);
    var rebuiltBefore = BuildFullSave(envir);
    var sectionsBefore = ComputeSections(envir);
    var rootBefore = RootHash(sectionsBefore);
    var tail = AnalyseTail(original, rebuiltBefore, envir);
    if (!tail.PrefixMatched && !tail.ExactMatch && !force)
    {
        Console.Error.WriteLine("REFUSING TO WRITE: fresh LoadDB()/resave roundtrip mismatch (unrelated bytes would change). Use --force to override.");
        return 3;
    }

    var index = BuildIndex(envir);
    var stats = new ApplyStats();
    var changedKeys = new List<string>();
    foreach (var entry in mapping.entries ?? new List<MapEntry>())
    {
        var key = Key(entry.kind, entry.index, entry.field);
        if (!index.TryGetValue(key, out var slot)) { stats.Missing++; Sample(stats, $"missing {key}"); continue; }
        var current = slot.get();
        if (string.Equals(current, entry.to, StringComparison.Ordinal)) { stats.AlreadyDone++; continue; }
        if (!string.Equals(current, entry.from, StringComparison.Ordinal))
        {
            stats.FromMismatch++;
            Sample(stats, $"fromMismatch {key}: db=\"{Trim(current)}\" expected=\"{Trim(entry.from)}\"");
            continue;
        }
        if (string.IsNullOrWhiteSpace(entry.to)) { stats.EmptyTarget++; continue; }
        slot.set(entry.to);
        stats.Changed++;
        stats.ChangedByKind[entry.kind] = stats.ChangedByKind.TryGetValue(entry.kind, out var c) ? c + 1 : 1;
        changedKeys.Add(key);
        Sample(stats, $"{key}: \"{Trim(entry.from)}\" -> \"{Trim(entry.to)}\"");
    }

    Console.WriteLine($"entries={mapping.entries?.Count ?? 0} changed={stats.Changed} alreadyDone={stats.AlreadyDone} missing={stats.Missing} fromMismatch={stats.FromMismatch} emptyTarget={stats.EmptyTarget}");
    foreach (var kv in stats.ChangedByKind) Console.WriteLine($"  {kv.Key}: {kv.Value}");
    foreach (var s in stats.Samples) Console.WriteLine("  sample " + s);

    // verify in memory before writing: only the intended fields changed
    var sectionsAfter = ComputeSections(envir);
    var rootAfter = RootHash(sectionsAfter);
    if (!dryRun)
    {
        if (stats.Changed == 0 && stats.FromMismatch == 0)
        {
            Console.WriteLine("nothing to do; database left untouched");
            return 0;
        }
        var backup = backupOption;
        if (!string.IsNullOrEmpty(backup))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
            File.Copy(dbPath, backup, true);
            Console.WriteLine($"backup: {backup}");
        }

        envir.SaveDB();

        if (tail.TailLength > 0)
        {
            // SaveDB() writes an empty (count=0) trailing GTMap section because the server
            // never loads it; splice the original section back in place of that empty marker.
            var saved = File.ReadAllBytes(dbPath);
            if (saved.Length < 4 || BitConverter.ToInt32(saved, saved.Length - 4) != 0)
                throw new Exception("unexpected trailing GTMap marker in freshly saved database");
            var prefixLength = saved.Length - 4;
            var withTail = new byte[prefixLength + tail.TailLength];
            Array.Copy(saved, 0, withTail, 0, prefixLength);
            Array.Copy(original, original.Length - tail.TailLength, withTail, prefixLength, tail.TailLength);
            File.WriteAllBytes(dbPath, withTail);
            Console.WriteLine($"restored write-only GTMap section: {tail.TailLength} bytes");
        }
        Console.WriteLine($"database saved: {dbPath} size={new FileInfo(dbPath).Length} (was {original.Length})");
        Console.WriteLine($"structure root: before={rootBefore} after={rootAfter} match={string.Equals(rootBefore, rootAfter, StringComparison.Ordinal)}");
        if (!string.Equals(rootBefore, rootAfter, StringComparison.Ordinal))
        {
            Console.Error.WriteLine("ERROR: structure fingerprint changed unexpectedly");
            return 5;
        }
    }
    else
    {
        Console.WriteLine("dry-run: nothing written");
        Console.WriteLine($"structure root: before={rootBefore} after={rootAfter} match={string.Equals(rootBefore, rootAfter, StringComparison.Ordinal)}");
    }
    return 0;
}

int Verify()
{
    var exportPath = Path.GetFullPath(Require("export"), invokeDir);
    var expected = JsonSerializer.Deserialize<ExportFile>(File.ReadAllText(exportPath)) ?? throw new Exception("invalid export file");
    var samples = options.TryGetValue("samples", out var s) ? int.Parse(s) : 20;

    var envir = LoadDatabase();
    var sections = ComputeSections(envir);
    var root = RootHash(sections);

    var ok = true;
    Console.WriteLine($"structure root: expected={expected.rootHash} actual={root} match={string.Equals(expected.rootHash, root, StringComparison.Ordinal)}");
    foreach (var exp in expected.sections)
    {
        var act = sections.FirstOrDefault(x => x.name == exp.name);
        var match = act != null && act.count == exp.count && string.Equals(act.hash, exp.hash, StringComparison.Ordinal);
        if (!match)
        {
            ok = false;
            Console.WriteLine($"  SECTION MISMATCH {exp.name}: expected count={exp.count} hash={exp.hash} actual count={act?.count} hash={act?.hash}");
        }
    }
    if (ok) Console.WriteLine("structure: PASS - every non-text field is unchanged");

    // per-entry check against the exported original text
    var index = BuildIndex(envir);
    int translated = 0, unchanged = 0, mismatch = 0, missing = 0;
    var leftover = new List<string>();
    foreach (var entry in expected.texts)
    {
        var key = Key(entry.kind, entry.index, entry.field);
        if (!index.TryGetValue(key, out var slot)) { missing++; continue; }
        var current = slot.get();
        if (string.Equals(current, entry.text, StringComparison.Ordinal))
        {
            unchanged++;
            if (LatinLetter.IsMatch(current)) leftover.Add($"{key}: \"{Trim(current)}\"");
        }
        else if (HasCjk(current))
        {
            translated++;
        }
        else
        {
            mismatch++;
            leftover.Add($"{key}: \"{Trim(current)}\"");
        }
    }
    Console.WriteLine($"exportedTexts={expected.texts.Count} translated={translated} unchanged={unchanged} other={mismatch} missing={missing}");

    var counts = CollectCounts(envir);
    PrintCounts(counts);
    if (leftover.Count > 0)
    {
        Console.WriteLine($"remaining English: {leftover.Count}");
        foreach (var line in leftover.Take(samples)) Console.WriteLine("  " + line);
        if (leftover.Count > samples) Console.WriteLine($"  ... and {leftover.Count - samples} more");
    }

    return ok ? 0 : 6;
}

// ---------------------------------------------------------------------------
// database load / save helpers
// ---------------------------------------------------------------------------

Envir LoadDatabase()
{
    // The server's LoadDB() binds GameShopItem.Info through Envir.Edit (a known quirk),
    // so populate the edit environment first to keep the game shop section intact.
    Envir.Edit.LoadDB();
    var envir = Envir.Main;
    if (!envir.LoadDB()) throw new Exception("LoadDB() returned false");
    return envir;
}

byte[] BuildFullSave(Envir envir)
{
    using var ms = new MemoryStream();
    using (var writer = new BinaryWriter(ms, Encoding.UTF8, true))
    {
        writer.Write(Envir.Version);
        writer.Write(Envir.CustomVersion);
        writer.Write(envir.MapIndex);
        writer.Write(envir.ItemIndex);
        writer.Write(envir.MonsterIndex);
        writer.Write(envir.NPCIndex);
        writer.Write(envir.QuestIndex);
        writer.Write(envir.GameshopIndex);
        writer.Write(envir.ConquestIndex);
        writer.Write(envir.RespawnIndex);

        writer.Write(envir.MapInfoList.Count);
        foreach (var x in envir.MapInfoList) x.Save(writer);

        writer.Write(envir.ItemInfoList.Count);
        foreach (var x in envir.ItemInfoList) x.Save(writer);

        writer.Write(envir.MonsterInfoList.Count);
        foreach (var x in envir.MonsterInfoList) x.Save(writer);

        writer.Write(envir.NPCInfoList.Count);
        foreach (var x in envir.NPCInfoList) x.Save(writer);

        writer.Write(envir.QuestInfoList.Count);
        foreach (var x in envir.QuestInfoList) x.Save(writer);

        envir.DragonInfo.Save(writer);

        writer.Write(envir.MagicInfoList.Count);
        foreach (var x in envir.MagicInfoList) x.Save(writer);

        writer.Write(envir.GameShopList.Count);
        foreach (var x in envir.GameShopList) x.Save(writer);

        writer.Write(envir.ConquestInfoList.Count);
        foreach (var x in envir.ConquestInfoList) x.Save(writer);

        envir.RespawnTick.Save(writer);

        writer.Write(envir.GTMapList.Count);
        foreach (var x in envir.GTMapList) x.Save(writer);
    }
    return ms.ToArray();
}

TailInfo AnalyseTail(byte[] original, byte[] rebuilt, Envir envir)
{
    var info = new TailInfo();
    if (RebuildBest(original, rebuilt))
    {
        info.ExactMatch = true;
        info.PrefixMatched = true;
        return info;
    }

    // A fresh LoadDB() never reads the trailing GTMap section (it is write-only legacy
    // data rebuilt from MapInfoList/guilds at server start), so the rebuilt file ends
    // with an empty GTMap list. Preserve the original tail verbatim.
    if (envir.GTMapList.Count == 0 && rebuilt.Length >= 4)
    {
        var prefixLen = rebuilt.Length - 4;
        if (BitConverter.ToInt32(rebuilt, prefixLen) == 0 && prefixLen <= original.Length)
        {
            var prefixOk = true;
            for (var i = 0; i < prefixLen; i++)
                if (original[i] != rebuilt[i]) { prefixOk = false; break; }
            if (prefixOk)
            {
                info.PrefixMatched = true;
                info.TailLength = original.Length - prefixLen;
            }
        }
    }
    return info;
}

bool RebuildBest(byte[] a, byte[] b) => a.Length == b.Length && a.AsSpan().SequenceEqual(b);

HeaderInfo Header(Envir envir) => new()
{
    mapIndex = envir.MapIndex,
    itemIndex = envir.ItemIndex,
    monsterIndex = envir.MonsterIndex,
    npcIndex = envir.NPCIndex,
    questIndex = envir.QuestIndex,
    gameshopIndex = envir.GameshopIndex,
    conquestIndex = envir.ConquestIndex,
    respawnIndex = envir.RespawnIndex
};

// ---------------------------------------------------------------------------
// structure fingerprints (fields that must never change)
// ---------------------------------------------------------------------------

List<SectionFp> ComputeSections(Envir envir)
{
    var sections = new List<SectionFp>
    {
        new() { name = "header", count = 1, hash = HexSha(string.Join("|", new[]
        {
            Envir.Version, Envir.CustomVersion, envir.MapIndex, envir.ItemIndex, envir.MonsterIndex,
            envir.NPCIndex, envir.QuestIndex, envir.GameshopIndex, envir.ConquestIndex, envir.RespawnIndex
        })) },
        Section("maps", envir.MapInfoList, x => x.Index, (x, w) => x.Save(w), null),
        Section("items", envir.ItemInfoList, x => x.Index, (x, w) => x.Save(w), x => ((ItemInfo)x).ToolTip = null),
        Section("monsters", envir.MonsterInfoList, x => x.Index, (x, w) => x.Save(w), null),
        Section("npcs", envir.NPCInfoList, x => x.Index, (x, w) => x.Save(w), null),
        Section("quests", envir.QuestInfoList, x => x.Index, (x, w) => x.Save(w), x =>
        {
            var q = (QuestInfo)x;
            q.GotoMessage = q.KillMessage = q.ItemMessage = q.FlagMessage = string.Empty;
        }),
        Section("dragon", new List<DragonInfo> { envir.DragonInfo }, _ => 0, (x, w) => x.Save(w), null),
        Section("magics", envir.MagicInfoList, x => (int)x.Spell, (x, w) => x.Save(w), null),
        Section("gameshop", envir.GameShopList, x => x.GIndex, (x, w) => x.Save(w), x => ((GameShopItem)x).Category = string.Empty),
        Section("conquests", envir.ConquestInfoList, x => x.Index, (x, w) => x.Save(w), x => ((ConquestInfo)x).Name = string.Empty),
        new() { name = "respawn", count = 1, hash = SaveHash(envir.RespawnTick, null, (o, w) => ((RespawnTimer)o).Save(w)) },
        Section("gtmaps", envir.GTMapList, x => x.Index, (x, w) => x.Save(w), null),
    };
    return sections;
}

SectionFp Section<T>(string name, List<T> list, Func<T, int> index, Action<T, BinaryWriter> save, Action<object> mask)
{
    var sb = new StringBuilder();
    foreach (var entity in list)
    {
        var h = SaveHash(entity, mask, (o, w) => save((T)o, w));
        sb.Append(index(entity)).Append(':').Append(h).Append('\n');
    }
    return new SectionFp { name = name, count = list.Count, hash = HexSha(sb.ToString()) };
}

string SaveHash(object entity, Action<object> mask, Action<object, BinaryWriter> save)
{
    var clone = ShallowClone(entity);
    mask?.Invoke(clone);
    using var ms = new MemoryStream();
    using (var writer = new BinaryWriter(ms, Encoding.UTF8, true)) save(clone, writer);
    return Convert.ToHexString(SHA256.HashData(ms.ToArray()));
}

object ShallowClone(object entity) => MemberwiseCloneMethod.Invoke(entity, null);

static string RootHash(List<SectionFp> sections) => HexSha(string.Join("\n", sections.Select(s => $"{s.name}|{s.count}|{s.hash}")));
static string HexSha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

// ---------------------------------------------------------------------------
// text candidates
// ---------------------------------------------------------------------------

List<TextEntry> CollectTexts(Envir envir, Dictionary<string, int> counts)
{
    var texts = new List<TextEntry>();

    void Add(string kind, int index, string field, string text)
    {
        var key = $"{kind}.{field}";
        counts.TryGetValue(key + ".total", out var total);
        counts[key + ".total"] = total + 1;
        if (LatinLetter.IsMatch(text))
        {
            texts.Add(new TextEntry { kind = kind, index = index, field = field, text = text, mixed = HasCjk(text) });
            counts.TryGetValue(key + ".english", out var english);
            counts[key + ".english"] = english + 1;
        }
    }

    for (var i = 0; i < envir.ItemInfoList.Count; i++)
    {
        var item = envir.ItemInfoList[i];
        if (string.IsNullOrWhiteSpace(item.ToolTip)) continue;
        Add("item", item.Index, "ToolTip", item.ToolTip);
    }
    foreach (var quest in envir.QuestInfoList)
    {
        foreach (var (field, value) in QuestMessages(quest))
            if (!string.IsNullOrWhiteSpace(value)) Add("quest", quest.Index, field, value);
    }
    for (var i = 0; i < envir.GameShopList.Count; i++)
    {
        var gs = envir.GameShopList[i];
        if (string.IsNullOrWhiteSpace(gs.Category)) continue;
        Add("gameshop", i, "Category", gs.Category);
    }
    for (var i = 0; i < envir.ConquestInfoList.Count; i++)
    {
        var c = envir.ConquestInfoList[i];
        if (string.IsNullOrWhiteSpace(c.Name)) continue;
        Add("conquest", i, "Name", c.Name);
    }

    return texts;
}

Dictionary<string, int> CollectCounts(Envir envir)
{
    var counts = new Dictionary<string, int>();
    counts["items.total"] = envir.ItemInfoList.Count;
    counts["items.tooltip.nonempty"] = envir.ItemInfoList.Count(x => !string.IsNullOrWhiteSpace(x.ToolTip));
    counts["items.tooltip.chinese"] = envir.ItemInfoList.Count(x => HasCjk(x.ToolTip ?? ""));
    counts["items.tooltip.english"] = envir.ItemInfoList.Count(x => LatinLetter.IsMatch(x.ToolTip ?? ""));
    counts["quests.total"] = envir.QuestInfoList.Count;
    counts["gameshop.total"] = envir.GameShopList.Count;
    counts["conquests.total"] = envir.ConquestInfoList.Count;
    counts["maps.total"] = envir.MapInfoList.Count;
    counts["monsters.total"] = envir.MonsterInfoList.Count;
    counts["npcs.total"] = envir.NPCInfoList.Count;
    counts["magics.total"] = envir.MagicInfoList.Count;
    return counts;
}

IEnumerable<(string field, string value)> QuestMessages(QuestInfo quest)
{
    yield return (nameof(QuestInfo.GotoMessage), quest.GotoMessage);
    yield return (nameof(QuestInfo.KillMessage), quest.KillMessage);
    yield return (nameof(QuestInfo.ItemMessage), quest.ItemMessage);
    yield return (nameof(QuestInfo.FlagMessage), quest.FlagMessage);
}

// key -> getter/setter
Dictionary<string, Slot> BuildIndex(Envir envir)
{
    var index = new Dictionary<string, Slot>(StringComparer.Ordinal);
    void Put(string kind, int i, string field, Func<string> get, Action<string> set) =>
        index[Key(kind, i, field)] = new Slot { get = get, set = set };

    foreach (var item in envir.ItemInfoList)
        Put("item", item.Index, "ToolTip", () => item.ToolTip, v => item.ToolTip = v);
    foreach (var quest in envir.QuestInfoList)
    {
        Put("quest", quest.Index, nameof(QuestInfo.GotoMessage), () => quest.GotoMessage, v => quest.GotoMessage = v);
        Put("quest", quest.Index, nameof(QuestInfo.KillMessage), () => quest.KillMessage, v => quest.KillMessage = v);
        Put("quest", quest.Index, nameof(QuestInfo.ItemMessage), () => quest.ItemMessage, v => quest.ItemMessage = v);
        Put("quest", quest.Index, nameof(QuestInfo.FlagMessage), () => quest.FlagMessage, v => quest.FlagMessage = v);
    }
    for (var i = 0; i < envir.GameShopList.Count; i++)
    {
        var gs = envir.GameShopList[i];
        var pos = i;
        Put("gameshop", pos, "Category", () => gs.Category, v => gs.Category = v);
    }
    for (var i = 0; i < envir.ConquestInfoList.Count; i++)
    {
        var c = envir.ConquestInfoList[i];
        var pos = i;
        Put("conquest", pos, "Name", () => c.Name, v => c.Name = v);
    }
    return index;
}

void PrintCounts(Dictionary<string, int> counts)
{
    foreach (var key in new[]
             {
                 "items.total", "items.tooltip.nonempty", "items.tooltip.chinese", "items.tooltip.english",
                 "quests.total", "gameshop.total", "conquests.total", "maps.total", "monsters.total", "npcs.total", "magics.total"
             })
        if (counts.TryGetValue(key, out var v)) Console.WriteLine($"  {key}={v}");
}

void Sample(ApplyStats stats, string line)
{
    if (stats.Samples.Count < 12) stats.Samples.Add(line);
}

string Key(string kind, int index, string field) => $"{kind}|{index}|{field}";
string Trim(string s) => s == null ? null : (s.Length <= 70 ? s : s.Substring(0, 67) + "...");
bool HasCjk(string s) => !string.IsNullOrEmpty(s) && Cjk.IsMatch(s);

// ---------------------------------------------------------------------------
// types
// ---------------------------------------------------------------------------



class Slot
{
    public Func<string> get;
    public Action<string> set;
}

class TailInfo
{
    public bool ExactMatch;
    public bool PrefixMatched;
    public int TailLength;
}

class HeaderInfo
{
    public int mapIndex, itemIndex, monsterIndex, npcIndex, questIndex, gameshopIndex, conquestIndex, respawnIndex;
}

class SectionFp
{
    public string name { get; set; }
    public int count { get; set; }
    public string hash { get; set; }
}

class TextEntry
{
    public string kind { get; set; }
    public int index { get; set; }
    public string field { get; set; }
    public string text { get; set; }
    public bool mixed { get; set; }
}

class ExportFile
{
    public string tool { get; set; } = "textdb";
    public string generatedAt { get; set; }
    public string database { get; set; }
    public int dbVersion { get; set; }
    public HeaderInfo header { get; set; }
    public List<SectionFp> sections { get; set; } = new();
    public string rootHash { get; set; }
    public Dictionary<string, int> counts { get; set; } = new();
    public List<TextEntry> texts { get; set; } = new();
}

class MappingFile
{
    public List<MapEntry> entries { get; set; } = new();
}

class MapEntry
{
    public string kind { get; set; }
    public int index { get; set; }
    public string field { get; set; }
    public string from { get; set; }
    public string to { get; set; }
}

class ApplyStats
{
    public int Changed, AlreadyDone, Missing, FromMismatch, EmptyTarget;
    public Dictionary<string, int> ChangedByKind = new();
    public List<string> Samples = new();
}
