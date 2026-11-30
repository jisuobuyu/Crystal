using System.Text.Json;
using Server.MirObjects;

namespace Server.MirEnvir
{
    /// <summary>
    /// Per-character GM panel overrides, persisted outside the character DB so the
    /// save format stays untouched. Applied automatically when the character logs in.
    /// </summary>
    internal static class GmOverrides
    {
        sealed class Row
        {
            public int AttackMs { get; set; }
            public int MoveLevel { get; set; }
        }

        static readonly object Lock = new();
        static Dictionary<string, Row> _rows = Load();
        static string FilePath => Path.Combine(".", "Configs", "GMOverrides.json");

        static Dictionary<string, Row> Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new Dictionary<string, Row>();
                var text = File.ReadAllText(FilePath);
                return JsonSerializer.Deserialize<Dictionary<string, Row>>(text)
                       ?? new Dictionary<string, Row>();
            }
            catch
            {
                return new Dictionary<string, Row>();
            }
        }

        static string Key(string name) => (name ?? "").Trim().ToLowerInvariant();

        public static bool TryApply(PlayerObject player)
        {
            if (player == null) return false;
            lock (Lock)
            {
                if (!_rows.TryGetValue(Key(player.Name), out var row)) return false;
                player.GM_AttackIntervalMs = row.AttackMs;
                player.GM_MoveSpeedLevel = row.MoveLevel;
                return true;
            }
        }

        public static void Save(string name, int attackMs, int moveLevel)
        {
            lock (Lock)
            {
                if (attackMs <= 0 && moveLevel <= 0) _rows.Remove(Key(name));
                else _rows[Key(name)] = new Row { AttackMs = attackMs, MoveLevel = moveLevel };

                try
                {
                    var dir = Path.GetDirectoryName(FilePath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(FilePath, JsonSerializer.Serialize(_rows,
                        new JsonSerializerOptions { WriteIndented = true }));
                }
                catch (Exception ex)
                {
                    Console.WriteLine("[GM] 保存强化设置失败：" + ex.Message);
                }
            }
        }
    }
}
