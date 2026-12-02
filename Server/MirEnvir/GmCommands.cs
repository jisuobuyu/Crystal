using System.Drawing;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;
using Server.MirNetwork;

namespace Server.MirEnvir
{
    /// <summary>User-facing failure that the companion panel should display verbatim.</summary>
    internal sealed class GmException : Exception
    {
        public GmException(string message) : base(message) { }
    }

    /// <summary>
    /// Server-side GM operations for the companion panel. Runs on the game thread
    /// (drained from Envir.WorkLoop), so it can touch PlayerObject state directly.
    /// </summary>
    internal static class GmCommands
    {
        public static object Execute(string op, JsonElement args, string remote)
        {
            // ops that must work without anyone in game
            if (op == "catalog") return Catalog();
            if (op == "diagnose") return Diagnose();
            if (op == "rates") return new { exp = Settings.ExpRate, drop = Settings.DropRate };

            if (op == "snapshot") return Snapshot(ResolvePlayer(args), remote);
            if (op != "execute") throw new GmException("未知操作：" + op);

            var action = GetString(args, "action");
            if (string.IsNullOrEmpty(action)) throw new GmException("缺少 action");
            var parameters = ParseParams(args);

            // actions that do not need an actor in game
            if (action == "broadcast") return Broadcast(parameters);
            if (action == "diagnose") return Diagnose();
            if (action == "set_exp_rate") return SetRate(parameters, false);
            if (action == "set_drop_rate") return SetRate(parameters, true);

            var player = ResolvePlayer(args);

            switch (action)
            {
                case "set_level": return SetLevel(player, parameters);
                case "add_exp": return AddExp(player, parameters);
                case "add_gold": return AddGold(player, parameters);
                case "give_item": return GiveItem(player, parameters);
                case "spawn_monster": return SpawnMonster(player, parameters);
                case "teleport": return TeleportNear(player, parameters);
                case "map_move": return MoveToMap(player, parameters);
                case "heal": return Heal(player);
                case "revive": return Revive(player);
                case "read_inventory": return ReadBag(player, player.Info.Inventory, "背包", "bag");
                case "read_equipment": return ReadBag(player, player.Info.Equipment, "装备", "equipment");
                case "read_storage": return ReadBag(player, player.Account.Storage, "仓库", "storage");
                case "expand_warehouse": return ExpandStorage(player);
                case "expand_backpack": return ExpandInventory(player);
                case "configure_class_boosts": return ConfigureBoosts(player, parameters);
                case "repair_equipment": return Repair(player);
                case "remote_pickup": return RemotePickup(player, parameters);
                case "identify_equipment": return Identify(player, parameters);
                case "set_pet_mode": return SetPetMode(player, parameters);
                case "return_previous_location": return ReturnPrevious(player);
                case "reset_skills": return ResetSkills(player);
                case "read_content": return ReadContent();
                case "learn_skill": return LearnSkill(player, parameters);
                case "unlock_all_skills": return UnlockAllSkills(player, parameters);
                case "clear_monsters": return ClearMonsters(player, parameters);
                case "recall_pets": return RecallPets(player);
                case "give_bundle": return GiveBundle(player, parameters);
                case "drop_item": return DropToGround(player, parameters);
                case "loot_scan": return LootScan(player, parameters);
                case "pickup_item": return PickupOne(player, parameters);
                case "set_attack_speed": return ConfigureBoosts(player, parameters);
                case "kick": return Kick(player, parameters);
                case "snapshot": return Snapshot(player, remote);
                default: throw new GmException("服务端尚未实现：" + action);
            }
        }

        // ------------------------------------------------------------------ state
        public static object Snapshot(PlayerObject player, string remote)
        {
            var map = player.CurrentMap;
            return new
            {
                connected = true,
                player = new
                {
                    name = player.Name,
                    job = (int)player.Class,
                    level = (int)player.Level,
                    exp = player.Experience,
                    max_exp = player.MaxExperience,
                    hp = player.HP,
                    max_hp = player.Stats[Stat.HP],
                    mp = player.MP,
                    max_mp = player.Stats[Stat.MP],
                    gold = player.Account?.Gold ?? 0,
                    bound_gold = 0,
                    map_id = map?.Info?.Index ?? 0,
                    map_title = map?.Info?.Title ?? "",
                    x = player.CurrentLocation.X,
                    y = player.CurrentLocation.Y,
                    bag_free = CountFree(player.Info.Inventory),
                },
                gm = true,
                remote,
                rates = new { exp = Settings.ExpRate, drop = Settings.DropRate },
                class_boosts = new
                {
                    attack_interval_ms = player.GM_AttackIntervalMs,
                    effective_ms = player.AttackSpeed,
                    move_speed = player.GM_MoveSpeedLevel,
                },
                server_time = DateTime.Now.ToString("HH:mm:ss"),
            };
        }

        static object Diagnose() => new
        {
            online = Envir.Main.Players.Count,
            names = Envir.Main.Players.Select(p => p.Name).ToList(),
            maps = Envir.Main.MapList.Count,
            items = Envir.Main.ItemInfoList.Count,
            monsters = Envir.Main.MonsterInfoList.Count,
            thread = Environment.CurrentManagedThreadId,
        };

        // ----------------------------------------------------------------- stats
        static object SetLevel(PlayerObject player, JsonElement p)
        {
            var level = GetInt(p, "level", 1, 1, 65535);
            player.Level = (ushort)level;
            player.RefreshStats();
            player.HP = player.Stats[Stat.HP];
            player.MP = player.Stats[Stat.MP];
            Sync(player);
            return new { message = $"已将 {player.Name} 设为 {level} 级" };
        }

        static object AddExp(PlayerObject player, JsonElement p)
        {
            var amount = GetInt(p, "amount", 1, 1, int.MaxValue);
            player.GainExp((uint)amount);
            Sync(player);
            return new { message = $"已增加 {amount} 经验" };
        }

        static object AddGold(PlayerObject player, JsonElement p)
        {
            var amount = GetInt(p, "amount", 1, 1, int.MaxValue);
            player.GainGold((uint)amount);
            return new { message = $"已增加 {amount} 金币" };
        }

        static object Heal(PlayerObject player)
        {
            player.HP = player.Stats[Stat.HP];
            player.MP = player.Stats[Stat.MP];
            Sync(player);
            return new { message = "已回满生命与魔法" };
        }

        static object Revive(PlayerObject player)
        {
            player.Revive(player.Stats[Stat.HP], true);
            Sync(player);
            return new { message = "已复活" };
        }

        // ------------------------------------------------------------------ items
        static object GiveItem(PlayerObject player, JsonElement p)
        {
            var name = FirstString(p, "name", "item", "item_name", "item_id");
            var count = GetInt(p, "count", GetInt(p, "quantity", 1, 1, 10000), 1, 10000);
            if (string.IsNullOrEmpty(name)) throw new GmException("缺少物品名");

            var info = int.TryParse(name, out var index)
                ? Envir.Main.GetItemInfo(index)
                : Envir.Main.GetItemInfo(name);
            if (info == null) throw new GmException("物品不存在：" + name);

            var item = new UserItem(info) { Count = (ushort)Math.Min(count, ushort.MaxValue) };
            player.GainItem(item);
            return new { message = $"已生成 {info.FriendlyName} x{count}" };
        }

        /// <summary>
        /// Read a container. The panel has three different expected shapes (equipment workshop,
        /// bag list, storage view), so each call gets its matching alias plus the plain item list.
        /// </summary>
        static object ReadBag(PlayerObject player, UserItem[] bag, string label, string shape)
        {
            var rows = new List<object>();
            var rich = new List<object>();
            for (var i = 0; i < bag.Length; i++)
            {
                var item = bag[i];
                if (item == null) continue;
                rows.Add(new
                {
                    tag = i,
                    slot = i,
                    item_id = item.Info?.Index ?? 0,
                    name = item.Info?.Name ?? "",
                    friendly = item.FriendlyName,
                    count = item.Count,
                    dura = item.CurrentDura,
                    max_dura = item.MaxDura,
                    added = item.AddedStats?.Count ?? 0,
                    awake = item.Awake != null && item.Awake.Type != AwakeType.None,
                });
                rich.Add(new
                {
                    tag = i,
                    item_id = item.Info?.Index ?? 0,
                    name = item.FriendlyName,
                    item_type = item.Info == null ? 0 : (int)item.Info.Type,
                    count = item.Count,
                    dura = item.CurrentDura,
                    max_dura = item.MaxDura,
                    affix_count = item.AddedStats?.Count ?? 0,
                    affixes = new object[0],
                });
            }

            return shape switch
            {
                "equipment" => (object)new
                {
                    message = $"装备共 {rows.Count} 件（Crystal 版只读，改造类操作不可用）",
                    label, items = rows, equipment = new { items = rich },
                },
                "storage" => new
                {
                    message = $"仓库共 {rows.Count} 件",
                    label, items = rows,
                    storage_inventory = new { bag = new object[0], warehouse = rich, expanded = new object[0], second_warehouse = new object[0] },
                },
                _ => new
                {
                    message = $"{label}共 {rows.Count} 件",
                    label, items = rows, equipment_inventory = new { bag = rich },
                },
            };
        }

        // ----------------------------------------------------------------- world
        static object SpawnMonster(PlayerObject player, JsonElement p)
        {
            var name = FirstString(p, "name", "monster", "monster_name", "monster_id");
            var count = GetInt(p, "count", GetInt(p, "quantity", 1, 1, 50), 1, 50);
            if (string.IsNullOrEmpty(name)) throw new GmException("缺少怪物名");

            var info = int.TryParse(name, out var index)
                ? Envir.Main.GetMonsterInfo(index, false)
                : Envir.Main.GetMonsterInfo(name);
            if (info == null) throw new GmException("怪物不存在：" + name);

            var spawned = 0;
            for (var i = 0; i < count; i++)
            {
                var monster = MonsterObject.GetMonster(info);
                if (monster == null) break;
                monster.GMMade = true;
                if (monster.Spawn(player.CurrentMap, player.CurrentLocation)) spawned++;
            }
            return new { message = $"已生成 {info.Name} x{spawned}" };
        }

        static object TeleportNear(PlayerObject player, JsonElement p)
        {
            var target = ResolveMap(p, null) ?? player.CurrentMap;
            var sameMap = target == player.CurrentMap;
            var x = Math.Clamp(GetInt(p, "x", sameMap ? player.CurrentLocation.X : target.Width / 2, -10000, 10000), 0, Math.Max(1, target.Width - 1));
            var y = Math.Clamp(GetInt(p, "y", sameMap ? player.CurrentLocation.Y : target.Height / 2, -10000, 10000), 0, Math.Max(1, target.Height - 1));
            player.GM_LastMap = player.CurrentMap;
            player.GM_LastLocation = player.CurrentLocation;
            player.GM_HasLast = true;
            player.Teleport(target, new Point(x, y), true);
            return sameMap
                ? new { message = $"已传送到 {x},{y}" }
                : new { message = $"已进入 {target.Info.Title} {x},{y}" };
        }

        static object MoveToMap(PlayerObject player, JsonElement p)
        {
            var map = ResolveMap(p, null);
            if (map == null) throw new GmException("缺少地图名或地图 ID");
            var x = Math.Clamp(GetInt(p, "x", map.Width / 2, -10000, 10000), 0, Math.Max(1, map.Width - 1));
            var y = Math.Clamp(GetInt(p, "y", map.Height / 2, -10000, 10000), 0, Math.Max(1, map.Height - 1));
            player.GM_LastMap = player.CurrentMap;
            player.GM_LastLocation = player.CurrentLocation;
            player.GM_HasLast = true;
            player.Teleport(map, new Point(x, y), true);
            return new { message = $"已进入地图 {map.Info.Title}" };
        }

        /// <summary>Resolve a map from map/map_id/map_name, accepting an index, a title or a file name.</summary>
        static Map ResolveMap(JsonElement p, Map fallback)
        {
            if (p.ValueKind != JsonValueKind.Object) return fallback;
            var raw = FirstString(p, "map_id", "map", "map_name", "name");
            if (string.IsNullOrEmpty(raw)) return fallback;
            if (int.TryParse(raw, out var index))
            {
                var byIndex = Envir.Main.GetMap(index);
                if (byIndex == null) throw new GmException("地图 ID 不存在：" + raw);
                return byIndex;
            }
            var byName = Envir.Main.GetMap(raw) ?? Envir.Main.GetMapByNameAndInstance(raw) ?? Envir.Main.GetMap(raw, false);
            if (byName == null) throw new GmException("地图不存在：" + raw);
            return byName;
        }

        // ------------------------------------------------------------ account
        static object ExpandStorage(PlayerObject player)
        {
            if (player.Account == null) throw new GmException("账号信息不可用");
            var size = player.Account.ExpandStorage();
            player.SendStorage();
            return new { message = $"仓库已扩展到 {size} 格" };
        }

        static object ExpandInventory(PlayerObject player)
        {
            var size = player.Info.ResizeInventory();
            Sync(player);
            return new { message = $"背包已扩展到 {size} 格" };
        }

        static object ResetSkills(PlayerObject player)
        {
            var count = player.Info.Magics.Count;
            player.Info.Magics.Clear();
            player.RefreshStats();
            // There is no "spell removed" packet, so the client keeps its list until relog.
            return new { message = $"已清空 {count} 个技能（重新登录后客户端列表才会同步）" };
        }

        static object ReadContent() => new
        {
            message = $"Crystal 没有套装/炼制/任务图鉴接口；物品 {Envir.Main.ItemInfoList.Count} 种、怪物 {Envir.Main.MonsterInfoList.Count} 种、地图 {Envir.Main.MapList.Count} 张",
            content = new object[0],
            counts = new
            {
                items = Envir.Main.ItemInfoList.Count,
                monsters = Envir.Main.MonsterInfoList.Count,
                maps = Envir.Main.MapList.Count,
            },
        };

        /// <summary>Restore durability on every equipped and carried item.</summary>
        static object Repair(PlayerObject player)
        {
            var repaired = 0;
            void Fix(UserItem item, bool equipped)
            {
                if (item == null || item.MaxDura == 0) return;
                if (item.CurrentDura >= item.MaxDura) return;
                item.CurrentDura = item.MaxDura;
                repaired++;
                if (equipped) player.Enqueue(new S.DuraChanged { UniqueID = item.UniqueID, CurrentDura = item.CurrentDura });
            }
            foreach (var item in player.Info.Equipment) Fix(item, true);
            foreach (var item in player.Info.Inventory) Fix(item, false);
            return new { message = $"已修复 {repaired} 件物品的耐久" };
        }

        /// <summary>Pick up every unowned item within a radius of the player.</summary>
        static object RemotePickup(PlayerObject player, JsonElement p)
        {
            var range = GetInt(p, "range", 3, 1, 8);
            var picked = 0;
            for (var dx = -range; dx <= range; dx++)
            for (var dy = -range; dy <= range; dy++)
            {
                var point = new Point(player.CurrentLocation.X + dx, player.CurrentLocation.Y + dy);
                if (!player.CurrentMap.ValidPoint(point)) continue;
                var cell = player.CurrentMap.GetCell(point);
                for (var i = cell.Objects.Count - 1; i >= 0; i--)
                {
                    if (!(cell.Objects[i] is ItemObject item)) continue;
                    if (item.Item == null) continue;
                    if (item.Owner != null && item.Owner != player) continue;
                    if (!player.CanGainItem(item.Item)) continue;
                    player.GainItem(item.Item);
                    player.CurrentMap.RemoveObject(item);
                    item.Despawn();
                    picked++;
                }
            }
            return new { message = $"远程拾取 {picked} 件物品" };
        }

        static object Identify(PlayerObject player, JsonElement p)
        {
            var changed = 0;
            foreach (var item in player.Info.Equipment)
            {
                if (item == null || item.Identified) continue;
                item.Identified = true;
                changed++;
            }
            foreach (var item in player.Info.Inventory)
            {
                if (item == null || item.Identified) continue;
                item.Identified = true;
                changed++;
            }
            return new { message = $"已鉴定 {changed} 件物品" };
        }

        static object SetPetMode(PlayerObject player, JsonElement p)
        {
            var mode = GetInt(p, "mode", 0, 0, 3);
            player.PMode = (PetMode)mode;
            player.Enqueue(new S.ChangePMode { Mode = player.PMode });
            player.Broadcast(new S.ChangePMode { Mode = player.PMode });
            return new { message = $"宠物模式已设为 {player.PMode}" };
        }

        static object ReturnPrevious(PlayerObject player)
        {
            if (!player.GM_HasLast || player.GM_LastMap == null)
                throw new GmException("没有可返回的位置（先使用一次传送）");
            var map = player.GM_LastMap;
            var point = player.GM_LastLocation;
            player.GM_HasLast = false;
            player.Teleport(map, point, true);
            return new { message = $"已返回 {point.X},{point.Y}" };
        }

        /// <summary>Global experience / drop multipliers (Settings.ExpRate / Settings.DropRate).</summary>
        static object SetRate(JsonElement p, bool drop)
        {
            var current = drop ? (int)Math.Round(Settings.DropRate) : (int)Math.Round(Settings.ExpRate);
            var value = GetInt(p, "multiplier", current, 1, 1000);
            if (drop) Settings.DropRate = value;
            else Settings.ExpRate = value;

            return new
            {
                message = drop
                    ? $"爆率已设为 {value} 倍（全局，重启服务端后恢复配置值）"
                    : $"经验倍率已设为 {value} 倍（全局，重启服务端后恢复配置值）",
                rates = new { exp = Settings.ExpRate, drop = Settings.DropRate },
            };
        }

        /// <summary>Attack interval is server-side; the rest of the BackMir boost set has no equivalent.</summary>
        static object ConfigureBoosts(PlayerObject player, JsonElement p)
        {
            var interval = GetInt(p, "attack_interval_ms", GetInt(p, "ms", player.GM_AttackIntervalMs, 0, 2000), 0, 2000);
            player.GM_AttackIntervalMs = interval;
            player.RefreshStats();

            var move = GetInt(p, "move_speed", 0, 0, 10);
            player.GM_MoveSpeedLevel = move;
            GmOverrides.Save(player.Name, interval, move);

            var ignored = new List<string>();
            foreach (var flag in new[] { "no_durability", "no_mana", "no_skill_cooldown", "warrior_fire",
                                         "ring_paralysis", "ring_shield", "ring_revive", "ring_teleport",
                                         "normal_damage", "normal_aggro", "no_potion_cost" })
                if (p.ValueKind == JsonValueKind.Object && p.TryGetProperty(flag, out var v) &&
                    v.ValueKind == JsonValueKind.True) ignored.Add(flag);

            var text = interval > 0
                ? $"攻速已设为 {interval} ms（生效值 {player.AttackSpeed} ms，越小越快）"
                : $"攻速已恢复原版计算（{player.AttackSpeed} ms）";
            // Movement pace is driven by the client's walk animation frames; the server can only
            // stop rejecting steps, it cannot make the client send them faster.
            text += move > 0
                ? $"；移速：服务端步进已放宽到 {600 - Math.Min(450, move * 45)} ms，但客户端行走动画未加速，实际速度不变"
                : "；移速已恢复原版";
            return new
            {
                message = text,
                attack_interval_ms = player.GM_AttackIntervalMs,
                effective_ms = player.AttackSpeed,
                move_speed = player.GM_MoveSpeedLevel,
                ignored,
            };
        }

        static object Broadcast(JsonElement p)
        {
            var message = GetString(p, "message");
            if (string.IsNullOrEmpty(message)) throw new GmException("缺少广播内容");
            Envir.Main.BroadcastToAll(new SpeechView { Message = message, Type = ChatType.System });
            return new { message = "已广播" };
        }

        static object Kick(PlayerObject player, JsonElement p)
        {
            var name = GetString(p, "name");
            var target = string.IsNullOrEmpty(name) ? player : Envir.Main.GetPlayer(name);
            if (target == null) throw new GmException("角色不在线：" + name);
            target.Connection?.SendDisconnect(0);
            return new { message = $"已断开 {target.Name}" };
        }

        // ---------------------------------------------------------------- skills
        static int SpellJob(int value) => value switch
        {
            >= 1 and <= 17 => 0,     // Warrior
            >= 31 and <= 55 => 1,    // Wizard
            >= 61 and <= 86 => 2,    // Taoist
            >= 91 and <= 107 => 3,   // Assassin
            >= 121 and <= 141 => 4,  // Archer
            _ => -1,
        };

        static Spell ResolveSpell(JsonElement p)
        {
            var raw = FirstString(p, "skill_id", "skill", "spell", "name");
            if (string.IsNullOrEmpty(raw)) throw new GmException("缺少技能名或技能 ID");
            if (int.TryParse(raw, out var id))
            {
                if (id <= 0 || id > byte.MaxValue || !Enum.IsDefined(typeof(Spell), (byte)id))
                    throw new GmException("技能 ID 不存在：" + raw);
                return (Spell)(byte)id;
            }
            if (Enum.TryParse(raw, true, out Spell parsed) && parsed != Spell.None) return parsed;
            throw new GmException("技能不存在：" + raw);
        }

        /// <summary>Returns true when the spell was newly added, false when an existing level changed.</summary>
        static bool GrantSpell(PlayerObject player, Spell spell, byte level)
        {
            var magic = player.Info.Magics.FirstOrDefault(m => m.Spell == spell);
            if (magic != null)
            {
                magic.Level = level;
                ViewPresenter.MagicLeveled(player, new MagicLeveledView
                {
                    ObjectID = player.ObjectID,
                    Spell = spell,
                    Level = level,
                    Experience = magic.Experience,
                });
                return false;
            }

            magic = new UserMagic(spell) { Level = level };
            player.Info.Magics.Add(magic);
            player.SendMagicInfo(magic);
            return true;
        }

        static object LearnSkill(PlayerObject player, JsonElement p)
        {
            var spell = ResolveSpell(p);
            var level = (byte)GetInt(p, "level", 3, 1, 3);
            var added = GrantSpell(player, spell, level);
            player.RefreshStats();
            return new { message = added ? $"已学会 {spell}（{level} 级）" : $"{spell} 已改为 {level} 级" };
        }

        static object UnlockAllSkills(PlayerObject player, JsonElement p)
        {
            var raw = GetString(p, "level");
            var level = (byte)3;
            if (!string.IsNullOrEmpty(raw) && raw != "max" && byte.TryParse(raw, out var parsed))
                level = (byte)Math.Clamp((int)parsed, 1, 3);

            var job = (int)player.Class;
            var learned = 0;
            var upgraded = 0;
            foreach (Spell spell in Enum.GetValues(typeof(Spell)))
            {
                if (spell == Spell.None) continue;
                if (SpellJob((int)spell) != job) continue;
                if (GrantSpell(player, spell, level)) learned++;
                else upgraded++;
            }

            player.RefreshStats();
            return new { message = $"已解锁 {learned} 个新技能，{upgraded} 个技能设为 {level} 级" };
        }

        // ----------------------------------------------------------------- world
        static object ClearMonsters(PlayerObject player, JsonElement p)
        {
            var radius = GetInt(p, "radius", 0, 0, 100);
            var killed = 0;
            foreach (var cell in player.CurrentMap.Cells)
            {
                if (cell?.Objects == null) continue;
                foreach (var ob in new List<MapObject>(cell.Objects))
                {
                    if (ob == null || ob.Race != ObjectType.Monster || ob.Dead) continue;
                    if (radius > 0 &&
                        (Math.Abs(ob.CurrentLocation.X - player.CurrentLocation.X) > radius ||
                         Math.Abs(ob.CurrentLocation.Y - player.CurrentLocation.Y) > radius)) continue;
                    ob.Die();
                    killed++;
                }
            }
            return new { message = radius > 0 ? $"已清理 {radius} 格内 {killed} 只怪物" : $"已清理本图 {killed} 只怪物" };
        }

        static object RecallPets(PlayerObject player)
        {
            var pets = player.Pets?.Where(t => t != null && !t.Dead).ToList() ?? new List<MonsterObject>();
            if (pets.Count == 0) throw new GmException("当前没有存活的宠物");
            var moved = 0;
            foreach (var pet in pets)
            {
                var point = pet.GetRandomPoint(10, 1, player.CurrentMap);
                if (pet.Teleport(player.CurrentMap, point)) moved++;
            }
            return new { message = $"已召回 {moved} 只宠物到身边" };
        }

        /// <summary>Put an item on the ground next to the player (used to exercise loot rules).</summary>
        static object DropToGround(PlayerObject player, JsonElement p)
        {
            var name = FirstString(p, "name", "item", "item_name", "item_id");
            if (string.IsNullOrEmpty(name)) throw new GmException("缺少物品名");
            var count = GetInt(p, "count", GetInt(p, "quantity", 1, 1, 1000), 1, 1000);
            var info = int.TryParse(name, out var index)
                ? Envir.Main.GetItemInfo(index)
                : Envir.Main.GetItemInfo(name);
            if (info == null) throw new GmException("物品不存在：" + name);

            var item = new UserItem(info) { Count = (ushort)Math.Min(count, ushort.MaxValue) };
            var ob = new ItemObject(player, item, false);
            if (!ob.Drop(1)) throw new GmException("附近没有可放置物品的空地");
            return new { message = $"已在脚下放置 {info.FriendlyName} x{count}", item = info.Name };
        }

        // --------------------------------------------------------------- loot rules
        /// <summary>
        /// List ground items near the player with everything the panel needs to filter
        /// them (type, grade, identification, added stats, awakening, owner, bag counts).
        /// </summary>
        static object LootScan(PlayerObject player, JsonElement p)
        {
            var range = GetInt(p, "radius", 2, 0, 10);
            var rows = new List<object>();
            for (var dx = -range; dx <= range; dx++)
            for (var dy = -range; dy <= range; dy++)
            {
                var point = new Point(player.CurrentLocation.X + dx, player.CurrentLocation.Y + dy);
                if (!player.CurrentMap.ValidPoint(point)) continue;
                var cell = player.CurrentMap.GetCell(point);
                if (cell?.Objects == null) continue;

                foreach (var ob in cell.Objects)
                {
                    if (!(ob is ItemObject ground)) continue;
                    if (ground.Gold > 0)
                    {
                        rows.Add(new
                        {
                            kind = "gold",
                            unique_id = "0",
                            name = "金币",
                            type = -1,
                            grade = 0,
                            identified = true,
                            awake = 0,
                            affixes = new object[0],
                            count = (int)ground.Gold,
                            x = point.X,
                            y = point.Y,
                            mine = ground.Owner == null || ground.Owner == player,
                            can_gain = true,
                        });
                        continue;
                    }

                    var item = ground.Item;
                    if (item?.Info == null) continue;

                    var affixes = new List<object>();
                    foreach (var pair in item.AddedStats.Values)
                        affixes.Add(new { stat = (int)pair.Key, name = pair.Key.ToString(), value = pair.Value });

                    rows.Add(new
                    {
                        kind = "item",
                        unique_id = item.UniqueID.ToString(),
                        item_id = item.Info.Index,
                        name = item.Info.Name,
                        friendly = item.FriendlyName,
                        type = (int)item.Info.Type,
                        grade = (int)item.Info.Grade,
                        identified = item.Identified,
                        awake = (int)item.Awake.Type,
                        awake_name = item.Awake.Type.ToString(),
                        affix_count = affixes.Count,
                        affixes,
                        count = item.Count,
                        x = point.X,
                        y = point.Y,
                        mine = ground.Owner == null || ground.Owner == player,
                        can_gain = player.CanGainItem(item),
                    });
                }
            }

            var byId = new Dictionary<int, int>();
            var byName = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var bag in player.Info.Inventory)
            {
                if (bag?.Info == null) continue;
                byId[bag.Info.Index] = byId.TryGetValue(bag.Info.Index, out var c) ? c + bag.Count : bag.Count;
                byName[bag.Info.Name] = byName.TryGetValue(bag.Info.Name, out var n) ? n + bag.Count : bag.Count;
            }

            return new
            {
                radius = range,
                items = rows,
                bag_counts = byId,
                bag_free = CountFree(player.Info.Inventory),
            };
        }

        /// <summary>Pick one specific ground item (item or gold pile) at an exact tile.</summary>
        static object PickupOne(PlayerObject player, JsonElement p)
        {
            var x = GetInt(p, "x", player.CurrentLocation.X, 0, 5000);
            var y = GetInt(p, "y", player.CurrentLocation.Y, 0, 5000);
            var unique = FirstString(p, "unique_id", "uid");
            var point = new Point(x, y);
            if (!player.CurrentMap.ValidPoint(point)) throw new GmException("坐标无效");
            var cell = player.CurrentMap.GetCell(point);
            if (cell?.Objects == null) throw new GmException("该格没有物品");

            foreach (var ob in new List<MapObject>(cell.Objects))
            {
                if (!(ob is ItemObject ground)) continue;
                if (ground.Owner != null && ground.Owner != player) continue;

                if (ground.Gold > 0)
                {
                    var gold = ground.Gold;
                    player.CurrentMap.RemoveObject(ground);
                    ground.Despawn();
                    player.GainGold(gold);
                    return new { message = $"已拾取金币 {gold}", picked = true };
                }

                var item = ground.Item;
                if (item?.Info == null) continue;
                if (!string.IsNullOrEmpty(unique) && item.UniqueID.ToString() != unique) continue;
                if (!player.CanGainItem(item)) throw new GmException("背包放不下：" + item.Info.Name);

                var friendly = item.FriendlyName;
                player.GainItem(item);
                player.CurrentMap.RemoveObject(ground);
                ground.Despawn();
                return new { message = $"已拾取 {friendly}", picked = true };
            }

            throw new GmException("没有符合条件的地面物品");
        }

        static object GiveBundle(PlayerObject player, JsonElement p)
        {
            if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("items", out var list) ||
                list.ValueKind != JsonValueKind.Array) throw new GmException("items 必须是数组");

            var given = new List<string>();
            var missing = new List<string>();
            foreach (var row in list.EnumerateArray())
            {
                if (given.Count >= 40) break;
                var name = FirstString(row, "name", "item", "item_id");
                if (string.IsNullOrEmpty(name))
                {
                    missing.Add("(空)");
                    continue;
                }
                var info = int.TryParse(name, out var index)
                    ? Envir.Main.GetItemInfo(index)
                    : Envir.Main.GetItemInfo(name);
                if (info == null)
                {
                    missing.Add(name);
                    continue;
                }
                var count = GetInt(row, "count", 1, 1, 10000);
                player.GainItem(new UserItem(info) { Count = (ushort)Math.Min(count, ushort.MaxValue) });
                given.Add(count > 1 ? $"{info.FriendlyName} x{count}" : info.FriendlyName);
            }

            var message = given.Count == 0 ? "没有生成任何物品" : $"已生成 {given.Count} 种物品";
            if (missing.Count > 0) message += $"；未找到：{string.Join("、", missing)}";
            return new { message, given, missing };
        }

        // ---------------------------------------------------------------- helpers
        public static object Catalog()
        {
            return new
            {
                items = Envir.Main.ItemInfoList.Select(i => new { id = i.Index, name = i.Name, type = (int)i.Type }).ToList(),
                monsters = Envir.Main.MonsterInfoList.Select(i => new { id = i.Index, name = i.Name }).ToList(),
                maps = Envir.Main.MapList.Select(i => new { id = i.Info.Index, name = i.Info.Title, file = i.Info.FileName }).ToList(),
                skills = SkillCatalog(),
                affixes = AffixCatalog(),
                awakes = AwakeCatalog(),
                quality_names = new[] { "无", "普通", "稀有", "传说", "神话", "英雄" },
                fireworks = new object[0],
                events = new object[0],
            };
        }

        /// <summary>Item added-stat keys, offered to the panel as affix types.</summary>
        static object[] AffixCatalog()
        {
            var rows = new List<object>();
            foreach (Stat stat in Enum.GetValues(typeof(Stat)))
            {
                var value = (int)stat;
                rows.Add(new { id = value, type = value, name = stat.ToString() });
            }
            return rows.ToArray();
        }

        /// <summary>Crystal awakening types, the closest analogue of BackMir potentials.</summary>
        static object[] AwakeCatalog()
        {
            var rows = new List<object>();
            foreach (AwakeType awake in Enum.GetValues(typeof(AwakeType)))
            {
                if (awake == AwakeType.None) continue;
                rows.Add(new { id = (int)awake, name = awake.ToString(), level = 0 });
            }
            return rows.ToArray();
        }

        static object[] SkillCatalog()
        {
            var rows = new List<object>();
            foreach (Spell spell in Enum.GetValues(typeof(Spell)))
            {
                var value = (int)spell;
                var job = SpellJob(value);
                if (job < 0) continue;
                rows.Add(new { id = value, name = spell.ToString(), job, maxLevel = 3 });
            }
            return rows.ToArray();
        }

        static PlayerObject ResolvePlayer(JsonElement args)
        {
            var name = GetString(args, "player");
            if (!string.IsNullOrEmpty(name))
            {
                var found = Envir.Main.GetPlayer(name);
                if (found == null) throw new GmException("角色不在线：" + name);
                return found;
            }
            if (Envir.Main.Players.Count == 1) return Envir.Main.Players[0];
            if (Envir.Main.Players.Count == 0) throw new GmException("当前没有在线角色，请先进入游戏");
            throw new GmException("在线角色不止一个，请指定 player");
        }

        static int CountFree(UserItem[] bag)
        {
            var free = 0;
            foreach (var item in bag) if (item == null) free++;
            return free;
        }

        static void Sync(PlayerObject player)
        {
            player.Enqueue(new S.LevelChanged
            {
                Level = player.Level,
                Experience = player.Experience,
                MaxExperience = player.MaxExperience,
            });
            player.Enqueue(new S.HealthChanged { HP = player.HP, MP = player.MP });
        }

        static JsonElement ParseParams(JsonElement args)
        {
            if (args.TryGetProperty("params", out var p) && p.ValueKind == JsonValueKind.Object) return p;
            return default;
        }

        static string FirstString(JsonElement element, params string[] names)
        {
            foreach (var name in names)
            {
                var value = GetString(element, name);
                if (!string.IsNullOrEmpty(value)) return value;
            }
            return null;
        }

        static string GetString(JsonElement element, string name)
        {
            if (element.ValueKind != JsonValueKind.Object) return null;
            if (!element.TryGetProperty(name, out var value)) return null;
            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.ToString(),
                _ => null,
            };
        }

        static int GetInt(JsonElement element, string name, int fallback, int min, int max)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value)) return fallback;
            int result;
            if (value.ValueKind == JsonValueKind.Number) result = value.GetInt32();
            else if (!int.TryParse(value.ToString(), out result)) return fallback;
            if (result < min || result > max) throw new GmException($"{name} 超出范围 [{min},{max}]");
            return result;
        }
    }
}
