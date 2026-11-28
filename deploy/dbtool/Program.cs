using System.Globalization;
using System.Text;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirEnvir;

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

if (args.Length == 0)
{
    Console.Error.WriteLine("usage: DbNameTool export --db <serverDir> --out <file.json>");
    Console.Error.WriteLine("       DbNameTool apply  --db <serverDir> --mapping <file.json> [--dry-run] [--limit N] [--types item,monster,npc,map,magic,quest]");
    return 1;
}

var command = args[0];
var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
for (var i = 1; i < args.Length; i++)
{
    var a = args[i];
    if (!a.StartsWith("--")) continue;
    var key = a[2..];
    if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) { options[key] = args[++i]; }
    else { options[key] = "true"; }
}

string Require(string name) => options.TryGetValue(name, out var v) ? v : throw new ArgumentException($"missing --{name}");

var dbDir = Path.GetFullPath(Require("db"));
if (!File.Exists(Path.Combine(dbDir, "Server.MirDB")))
{
    Console.Error.WriteLine($"Server.MirDB not found in {dbDir}");
    return 2;
}

Directory.SetCurrentDirectory(dbDir);

try
{
    if (command.Equals("export", StringComparison.OrdinalIgnoreCase))
    {
        var output = Path.GetFullPath(Require("out"));
        var envir = Envir.Main;
        if (!envir.LoadDB())
        {
            Console.Error.WriteLine("LoadDB() returned false");
            return 3;
        }

        var export = new DbExport
        {
            items = envir.ItemInfoList.Select(x => new NameRecord { i = x.Index, n = x.Name, fp = $"T{(int)x.Type}|G{(int)x.Grade}|Im{x.Image}|P{x.Price}|S{x.Shape}|W{x.Weight}" }).ToList(),
            monsters = envir.MonsterInfoList.Select(x => new NameRecord { i = x.Index, n = x.Name, fp = $"AI{x.AI}|Im{(int)x.Image}|Lv{x.Level}|Exp{x.Experience}|D{x.DropPath}" }).ToList(),
            npcs = envir.NPCInfoList.Select(x => new NameRecord { i = x.Index, n = x.Name, fp = $"M{x.MapIndex}|X{x.Location.X}|Y{x.Location.Y}|Im{x.Image}|R{x.Rate}|F{x.FileName}" }).ToList(),
            maps = envir.MapInfoList.Select(x => new NameRecord { i = x.Index, n = x.Title, fp = $"F{x.FileName}|M{x.MiniMap}|B{x.BigMap}" }).ToList(),
            magics = envir.MagicInfoList.Select(x => new NameRecord { i = (int)x.Spell, n = x.Name, fp = $"Sp{(int)x.Spell}|Ic{x.Icon}|N1{x.Need1}|N2{x.Need2}|N3{x.Need3}" }).ToList(),
            quests = envir.QuestInfoList.Select(x => new NameRecord { i = x.Index, n = x.Name, fp = $"F{x.FileName}|Npc{x.NpcIndex}" }).ToList(),
        };

        File.WriteAllText(output, JsonSerializer.Serialize(export, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        Console.WriteLine($"exported: items={export.items.Count} monsters={export.monsters.Count} npcs={export.npcs.Count} maps={export.maps.Count} magics={export.magics.Count} quests={export.quests.Count}");
        return 0;
    }

    if (command.Equals("apply", StringComparison.OrdinalIgnoreCase))
    {
        var mappingPath = Path.GetFullPath(Require("mapping"));
        var dryRun = options.ContainsKey("dry-run");
        var limit = options.TryGetValue("limit", out var ls) ? int.Parse(ls) : int.MaxValue;
        var types = (options.TryGetValue("types", out var ts) ? ts : "item,monster,npc,map,magic,quest").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var mapping = JsonSerializer.Deserialize<DbMapping>(File.ReadAllText(mappingPath));
        if (mapping == null) { Console.Error.WriteLine("invalid mapping file"); return 4; }

        var envir = Envir.Main;
        if (!envir.LoadDB()) { Console.Error.WriteLine("LoadDB() returned false"); return 3; }

        var stats = new ApplyStats();

        void Apply<T>(List<T> list, List<MapEntry> entries, Func<T, int> index, Func<T, string> name, Action<T, string> setName, Func<T, string> fp, string label)
        {
            if (!types.Contains(label)) return;
            var lookup = new Dictionary<int, T>();
            foreach (var record in list) lookup[index(record)] = record;
            var applied = 0;
            foreach (var entry in entries)
            {
                if (applied >= limit) break;
                if (!lookup.TryGetValue(entry.i, out var record)) { stats.Missing++; continue; }
                var currentFp = fp(record);
                if (!string.Equals(currentFp, entry.fp, StringComparison.Ordinal)) { stats.FingerprintMismatch++; continue; }
                if (string.Equals(name(record), entry.to, StringComparison.Ordinal)) { stats.AlreadyDone++; continue; }
                if (!string.Equals(name(record), entry.from, StringComparison.Ordinal)) { stats.NameMismatch++; continue; }
                setName(record, entry.to);
                applied++;
                stats.Changed++;
                if (stats.Samples.Count < 15) stats.Samples.Add($"{label}:{entry.i}: {entry.from} -> {entry.to}");
            }
            stats.PerType[label] = (applied, entries.Count);
        }

        Apply(envir.ItemInfoList, mapping.items ?? new(), x => x.Index, x => x.Name, (x, v) => x.Name = v, x => $"T{(int)x.Type}|G{(int)x.Grade}|Im{x.Image}|P{x.Price}|S{x.Shape}|W{x.Weight}", "item");
        Apply(envir.MonsterInfoList, mapping.monsters ?? new(), x => x.Index, x => x.Name, (x, v) => x.Name = v, x => $"AI{x.AI}|Im{(int)x.Image}|Lv{x.Level}|Exp{x.Experience}|D{x.DropPath}", "monster");
        Apply(envir.NPCInfoList, mapping.npcs ?? new(), x => x.Index, x => x.Name, (x, v) => x.Name = v, x => $"M{x.MapIndex}|X{x.Location.X}|Y{x.Location.Y}|Im{x.Image}|R{x.Rate}|F{x.FileName}", "npc");
        Apply(envir.MapInfoList, mapping.maps ?? new(), x => x.Index, x => x.Title, (x, v) => x.Title = v, x => $"F{x.FileName}|M{x.MiniMap}|B{x.BigMap}", "map");
        Apply(envir.MagicInfoList, mapping.magics ?? new(), x => (int)x.Spell, x => x.Name, (x, v) => x.Name = v, x => $"Sp{(int)x.Spell}|Ic{x.Icon}|N1{x.Need1}|N2{x.Need2}|N3{x.Need3}", "magic");
        Apply(envir.QuestInfoList, mapping.quests ?? new(), x => x.Index, x => x.Name, (x, v) => x.Name = v, x => $"F{x.FileName}|Npc{x.NpcIndex}", "quest");

        // A few database fields store entity names as plain text rather than through
        // the list being renamed (the dragon boss name is looked up by name at load).
        var byNormalized = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in mapping.items.Concat(mapping.monsters).Concat(mapping.npcs))
        {
            var key = NormalizeName(entry.from);
            if (key.Length > 0 && !byNormalized.ContainsKey(key)) byNormalized[key] = entry.to;
        }

        var dragonFields = 0;
        if (envir.DragonInfo != null)
        {
            foreach (var field in new[] { nameof(envir.DragonInfo.MonsterName), nameof(envir.DragonInfo.BodyName) })
            {
                var current = field == nameof(envir.DragonInfo.MonsterName) ? envir.DragonInfo.MonsterName : envir.DragonInfo.BodyName;
                if (string.IsNullOrEmpty(current)) continue;
                if (!byNormalized.TryGetValue(NormalizeName(current), out var translated)) continue;
                if (translated == current) continue;
                if (field == nameof(envir.DragonInfo.MonsterName)) envir.DragonInfo.MonsterName = translated;
                else envir.DragonInfo.BodyName = translated;
                stats.Changed++;
                dragonFields++;
                if (stats.Samples.Count < 15) stats.Samples.Add($"dragon:{field}: {current} -> {translated}");
            }
        }
        if (dragonFields > 0) Console.WriteLine($"dragon fields updated: {dragonFields}");

        foreach (var type in stats.PerType)
            Console.WriteLine($"{type.Key}: changed {type.Value.applied}/{type.Value.total}");
        Console.WriteLine($"changed={stats.Changed} alreadyDone={stats.AlreadyDone} missing={stats.Missing} fpMismatch={stats.FingerprintMismatch} nameMismatch={stats.NameMismatch}");
        foreach (var sample in stats.Samples) Console.WriteLine("  " + sample);

        if (dryRun)
        {
            Console.WriteLine("dry-run: nothing written");
            return 0;
        }

        if (stats.Changed == 0)
        {
            Console.WriteLine("nothing to do; database left untouched");
            return 0;
        }

        envir.SaveDB();
        Console.WriteLine("database saved");
        return 0;
    }

    Console.Error.WriteLine($"unknown command: {command}");
    return 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine("ERROR: " + ex);
    return 99;
}


static string NormalizeName(string value)
{
    var builder = new System.Text.StringBuilder();
    foreach (var c in value)
    {
        if (char.IsWhiteSpace(c)) continue;
        builder.Append(char.ToLowerInvariant(c));
    }
    return builder.ToString();
}

class NameRecord
{
    public int i { get; set; }
    public string n { get; set; } = "";
    public string fp { get; set; } = "";
}

class MapEntry
{
    public int i { get; set; }
    public string from { get; set; } = "";
    public string to { get; set; } = "";
    public string fp { get; set; } = "";
}

class DbExport
{
    public List<NameRecord> items { get; set; } = new();
    public List<NameRecord> monsters { get; set; } = new();
    public List<NameRecord> npcs { get; set; } = new();
    public List<NameRecord> maps { get; set; } = new();
    public List<NameRecord> magics { get; set; } = new();
    public List<NameRecord> quests { get; set; } = new();
}

class DbMapping
{
    public List<MapEntry> items { get; set; } = new();
    public List<MapEntry> monsters { get; set; } = new();
    public List<MapEntry> npcs { get; set; } = new();
    public List<MapEntry> maps { get; set; } = new();
    public List<MapEntry> magics { get; set; } = new();
    public List<MapEntry> quests { get; set; } = new();
}

class ApplyStats
{
    public int Changed;
    public int AlreadyDone;
    public int Missing;
    public int FingerprintMismatch;
    public int NameMismatch;
    public List<string> Samples = new();
    public Dictionary<string, (int applied, int total)> PerType = new();
}
