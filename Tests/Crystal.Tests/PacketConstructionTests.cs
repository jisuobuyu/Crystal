using System.Text.RegularExpressions;
using System.Text;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// The object model decides what happened; the seams decide what the client is told
    /// (docs/adr/0010, 0011 and 0013). This is the ratchet on that boundary: <c>PlayerObject</c> may
    /// only name the packet types listed below, and every entry has to still be needed, so the list
    /// is only ever able to shrink. It is empty now, which is the point of having it. The two checks
    /// at the end make the other direction stick: a family's packet types are named only in the seam
    /// that owns them, and in the files the list allows.
    /// </summary>
    public class PacketConstructionTests
    {
        /// <summary>
        /// Packet types still built in <c>PlayerObject</c>, and why each one is still there. There are
        /// none: the last five were the GM dispatcher's, and they went to <c>SpeechView</c>,
        /// <c>ItemEffect</c>s and two size views. An entry added here is a debt, and the staleness
        /// check fails the moment the site it excuses is gone.
        /// </summary>
        private static readonly Dictionary<string, string> StillBuiltHere = new Dictionary<string, string>();

        [Fact]
        public void PlayerObjectBuildsOnlyThePacketsTheBoundaryNames()
        {
            var built = BuiltPacketTypes();

            var unexpected = built
                .Where(type => !StillBuiltHere.ContainsKey(type))
                .OrderBy(type => type, StringComparer.Ordinal)
                .ToList();

            Assert.True(unexpected.Count == 0,
                "PlayerObject builds packets that the boundary does not list. Return an outcome or push a " +
                "view instead (docs/adr/0013-views-are-pushed.md):\n" + string.Join("\n", unexpected));
        }

        [Fact]
        public void TheBoundaryListHasNoStaleEntries()
        {
            var built = BuiltPacketTypes();

            var stale = StillBuiltHere.Keys
                .Where(type => !built.Contains(type))
                .OrderBy(type => type, StringComparer.Ordinal)
                .ToList();

            Assert.True(stale.Count == 0,
                "these packet types are no longer built in PlayerObject; delete their entries:\n" +
                string.Join("\n", stale));
        }

        /// <summary>
        /// The monsters the client draws with the player packet used to build it by hand, twelve times.
        /// They publish a <c>PlayerInfoView</c> now and <c>ObjectInfoPackets</c> names the bytes, so
        /// this keeps the next one from starting a new copy. See docs/adr/0014-getinfo-stays-a-value.md.
        /// </summary>
        [Fact]
        public void NoMonsterBuildsThePlayerPacketByHand()
        {
            var offenders = Directory
                .EnumerateFiles(Path.Combine(Root(), "Server", "MirObjects", "Monsters"), "*.cs")
                .Where(file =>
                {
                    var code = CodeIn(file);
                    return code.Contains("new S.ObjectPlayer") || code.Contains("new ServerPackets.ObjectPlayer");
                })
                .Select(Path.GetFileName)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();

            Assert.True(offenders.Count == 0,
                "these monsters build the player packet by hand; publish a PlayerInfoView instead " +
                "(docs/adr/0014-getinfo-stays-a-value.md):\n" + string.Join("\n", offenders));
        }

        /// <summary>
        /// The monster packet used to be built in <c>MonsterObject</c> and then cast back out of
        /// <c>base.GetInfo()</c> by fifteen subclasses that each changed one flag. They copy a
        /// <c>MonsterInfoView</c> now, so this is the only ratchet the family needs.
        /// </summary>
        [Fact]
        public void NoMonsterBuildsTheMonsterPacketByHand()
        {
            var sources = new[] { Path.Combine(Root(), "Server", "MirObjects", "MonsterObject.cs") }
                .Concat(Directory.EnumerateFiles(Path.Combine(Root(), "Server", "MirObjects", "Monsters"), "*.cs"));

            var offenders = sources
                .Where(file =>
                {
                    var code = CodeIn(file);
                    return code.Contains("new S.ObjectMonster") || code.Contains("new ServerPackets.ObjectMonster");
                })
                .Select(Path.GetFileName)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();

            Assert.True(offenders.Count == 0,
                "these files build the monster packet by hand; copy a MonsterInfoView instead " +
                "(docs/adr/0014-getinfo-stays-a-value.md):\n" + string.Join("\n", offenders));
        }

        /// <summary>
        /// The four small families — NPC, item, gold, spell and scenery — each publish a record now.
        /// They are grouped in one check because each is one file and one factory, which is the whole
        /// point of them being the easy end of the migration.
        /// </summary>
        [Fact]
        public void TheSmallWorldObjectsDoNotBuildTheirOwnPackets()
        {
            var packetTypes = new[] { "ObjectNPC", "ObjectItem", "ObjectGold", "ObjectSpell", "ObjectDeco" };

            var offenders = Directory
                .EnumerateFiles(Path.Combine(Root(), "Server", "MirObjects"), "*.cs", SearchOption.AllDirectories)
                .SelectMany(file =>
                {
                    var code = CodeIn(file);
                    return packetTypes
                        .Where(type => code.Contains("new S." + type) || code.Contains("new ServerPackets." + type))
                        .Select(type => Path.GetFileName(file) + " (" + type + ")");
                })
                .OrderBy(entry => entry, StringComparer.Ordinal)
                .ToList();

            Assert.True(offenders.Count == 0,
                "these objects build their own packet; publish a record instead " +
                "(docs/adr/0014-getinfo-stays-a-value.md):\n" + string.Join("\n", offenders));
        }

        /// <summary>
        /// The packets an object uses to announce its own action or presence — walk, run, melee, the
        /// ranged attack, the player's own location, and leaving/showing/hiding — used to be named in
        /// the object model. Each family now has exactly one network-layer class that names them
        /// (docs/adr/0015), and this fails when the object model names one again, when a presenter
        /// stops naming one, or when a third file starts.
        /// </summary>
        [Fact]
        public void TheAnnouncementAndPresencePacketsAreOnlyNamedByTheirPresenters()
        {
            var expected = new Dictionary<string, string[]>
            {
                ["ObjectWalk"] = Action,
                ["ObjectRun"] = Action,
                ["ObjectTurn"] = Action,
                ["ObjectPushed"] = Action,
                ["ObjectBackStep"] = Action,
                ["UserBackStep"] = Action,
                ["ObjectDash"] = Action,
                ["UserDash"] = Action,
                ["ObjectDashFail"] = Action,
                ["UserDashFail"] = Action,
                ["ObjectDashAttack"] = Action,
                ["UserDashAttack"] = Action,
                ["ObjectAttack"] = Action,
                ["ObjectRangeAttack"] = Action,
                ["Struck"] = Action,
                ["ObjectStruck"] = Action,
                ["ObjectMagic"] = Action,
                ["Magic"] = Action,
                ["MagicCast"] = Action,
                ["Pushed"] = Action,
                ["RangeAttack"] = Action,
                ["ObjectSitDown"] = Action,
                ["ObjectDied"] = Presence,
                ["ObjectRevived"] = Presence,
                ["UserLocation"] = Presence,
                ["ObjectRemove"] = Presence,
                ["ObjectShow"] = Presence,
                ["ObjectHide"] = Presence,
                ["ObjectTeleportIn"] = Presence,
                ["ObjectTeleportOut"] = Presence,
                ["ObjectHidden"] = Presence,
            };

            AssertNamedOnlyBy(expected);
        }

        /// <summary>
        /// The four item echoes — the cell an item left, the cell it arrived in, the item as it now
        /// is, and a durability put back — were the last packets the shared human inventory code built
        /// itself: twenty-five sites across the player, the hero and the NPC scripts, plus the world's
        /// rental sweep. Each names one client — the player's own, or a hero's owner — and only
        /// <c>ItemEffectPresenter</c> writes the bytes (docs/adr/0016). <c>MirConnection</c> is the
        /// second allowed namer of <c>DeleteItem</c>: its echo of the request is the adapter's job,
        /// not an effect's (docs/adr/0008).
        /// </summary>
        [Fact]
        public void TheItemEchoesAreOnlyNamedByTheItemEffectPresenter()
        {
            var expected = new Dictionary<string, string[]>
            {
                ["DeleteItem"] = new[] { "ItemEffectPresenter.cs", "MirConnection.cs" },
                ["RefreshItem"] = ItemEffects,
                ["ItemRepaired"] = ItemEffects,
                ["GainedItem"] = ItemEffects,
            };

            AssertNamedOnlyBy(expected);
        }

        /// <summary>
        /// The guild's windows are views (docs/adr/0013): the roster, the status line, the buff window,
        /// the notice, the experience bar and both halves of the storage window. They used to be built
        /// in <c>GuildObject</c> behind a <c>SendServerPacket</c> helper that took a packet, so any
        /// caller could hand the guild bytes to forward; the helper is gone and only
        /// <c>ViewPresenter</c> names these types now. <c>MirConnection</c> is the second allowed namer
        /// of <c>GuildStorageItemChange</c>, for the echo of a move request (docs/adr/0008).
        /// </summary>
        [Fact]
        public void TheGuildWindowsAreOnlyNamedByTheViewPresenter()
        {
            var expected = new Dictionary<string, string[]>
            {
                ["GuildMemberChange"] = Views,
                ["GuildStatus"] = Views,
                ["GuildNoticeChange"] = Views,
                ["GuildExpGain"] = Views,
                ["GuildBuffList"] = Views,
                ["GuildStorageGoldChange"] = Views,
                ["GuildStorageItemChange"] = new[] { "ViewPresenter.cs", "MirConnection.cs" },
                ["GuildStorageList"] = Views,
                ["GuildInvite"] = Views,
                ["GuildTerritoryPage"] = Views,
            };

            AssertNamedOnlyBy(expected);
        }

        /// <summary>
        /// The state family — the buffs on a body, its channel, its elemental orbs, a transform, the
        /// binding-shot marker, a defused delayed explosion and a magic's cooldown — was the last
        /// family the object model named itself. <c>StatePackets</c> names it now, and the magic
        /// level-up goes through the view that already existed (docs/adr/0015). The body's own copy
        /// names its client, which is why <c>HeroObject.Enqueue</c>'s forwarding list could be deleted.
        /// </summary>
        [Fact]
        public void TheStateFamilyIsOnlyNamedByItsPresenters()
        {
            var expected = new Dictionary<string, string[]>
            {
                ["AddBuff"] = State,
                ["RemoveBuff"] = State,
                ["PauseBuff"] = State,
                ["SetElemental"] = State,
                ["SetConcentration"] = State,
                ["TransformUpdate"] = State,
                ["SetBindingShot"] = State,
                ["RemoveDelayedExplosion"] = State,
                ["MagicDelay"] = State,
                ["MagicLeveled"] = Views,
            };

            AssertNamedOnlyBy(expected);
        }

        /// <summary>
        /// The last leftovers where the seam already existed and the object model was still building
        /// its own copy: a chat line, speech over a body, a spell toggle, a group member's location,
        /// gold or credit leaving the purse, and the hero's spawn state. No presenter needed a new arm
        /// for any of them — which is the point: these were never design questions, just sites that
        /// were missed. The spell toggle is a fix as well: the client has had a Hero branch for it as
        /// long as the packet has existed, and the hero's forwarding list never carried it.
        /// <c>MirConnection</c> is the second allowed namer of <c>LoseGold</c>, for the echo of a gold
        /// offer (docs/adr/0008).
        /// </summary>
        [Fact]
        public void TheLeftoverTypesAreOnlyNamedByTheirPresenters()
        {
            var expected = new Dictionary<string, string[]>
            {
                ["Chat"] = Views,
                ["ObjectChat"] = Views,
                ["SpellToggle"] = Views,
                ["SendMemberLocation"] = Views,
                ["LoseGold"] = new[] { "ItemEffectPresenter.cs", "MirConnection.cs" },
                ["LoseCredit"] = ItemEffects,
                ["UpdateHeroSpawnState"] = ItemEffects,
            };

            AssertNamedOnlyBy(expected);
        }

        /// <summary>
        /// How an object is labelled — the name colour (the body's own copy and an observer's copy are
        /// two packets), the name, and the guild line beside it. A body renames itself when a pet is
        /// tamed or released and recolours itself when a war starts or ends; both used to be built in
        /// the object model.
        /// </summary>
        [Fact]
        public void TheLabelPacketsAreOnlyNamedByAppearancePackets()
        {
            var expected = new Dictionary<string, string[]>
            {
                ["ColourChanged"] = Appearance,
                ["ObjectColourChanged"] = Appearance,
                ["ObjectName"] = Appearance,
                ["ObjectGuildNameChanged"] = Appearance,
                ["ObjectLevelEffects"] = Appearance,
            };

            AssertNamedOnlyBy(expected);
        }

        /// <summary>
        /// The packets an NPC script uses to talk to one client: its panels (which mostly carry nothing
        /// but themselves), the input box, a page of dialogue, the two commands it can issue, and the
        /// NPC's own portrait update. They were twenty-four separate one-line constructions in the
        /// script interpreter. The bag-and-equipment redraw that goes with them is a view instead
        /// (docs/adr/0013), and `ParcelCollected` is also answered by the connection's echo of the
        /// collect request (docs/adr/0008).
        /// </summary>
        [Fact]
        public void TheNpcDialoguePacketsAreOnlyNamedByNpcPackets()
        {
            var expected = new Dictionary<string, string[]>
            {
                ["NPCSell"] = Npc,
                ["NPCRefine"] = Npc,
                ["NPCRepair"] = Npc,
                ["NPCSRepair"] = Npc,
                ["NPCCheckRefine"] = Npc,
                ["NPCStorage"] = Npc,
                ["NPCConsign"] = Npc,
                ["NPCReplaceWedRing"] = Npc,
                ["NPCRequestInput"] = Npc,
                ["NPCResponse"] = Npc,
                ["NPCAwakening"] = Npc,
                ["NPCDisassemble"] = Npc,
                ["NPCDowngrade"] = Npc,
                ["NPCReset"] = Npc,
                ["NPCPearlGoods"] = Npc,
                ["NPCImageUpdate"] = Npc,
                ["CraftItem"] = Npc,
                ["MailSendRequest"] = Npc,
                ["ParcelCollected"] = new[] { "NpcPackets.cs", "MirConnection.cs" },
                ["GuildNameRequest"] = Npc,
                ["GuildRequestWar"] = Npc,
                ["HeroCreateRequest"] = Npc,
                ["OpenBrowser"] = Npc,
                ["PlaySound"] = Npc,
                ["Roll"] = Npc,
                ["UserSlotsRefresh"] = Views,
            };

            AssertNamedOnlyBy(expected);
        }

        /// <summary>
        /// The body's numbers: the health and mana bars (the body's own copy and an observer's copy are
        /// different packets), the level-up effect, the experience a hero just earned and the class
        /// stat table. The spawned hero's whole drawing is a view instead (docs/adr/0013), because it
        /// carries grids and a spell list rather than a figure.
        /// </summary>
        [Fact]
        public void TheStatPacketsAreOnlyNamedByStatPackets()
        {
            var expected = new Dictionary<string, string[]>
            {
                ["HealthChanged"] = Stats,
                ["ObjectHealth"] = Stats,
                ["HeroHealthChanged"] = Stats,
                ["HeroLevelChanged"] = Stats,
                ["BaseStatsInfo"] = Stats,
                ["HeroBaseStatsInfo"] = Stats,
                ["ObjectMana"] = Stats,
                ["GainHeroExperience"] = Stats,
                ["ObjectLeveled"] = Stats,
                ["HeroInformation"] = Views,
            };

            AssertNamedOnlyBy(expected);
        }

        /// <summary>
        /// The effects drawn in the world — on a body, over a cell, a floating damage figure, a
        /// projectile — and the finished pick swing, which is a view because it draws a body becoming a
        /// skeleton. Sorting the last broadcasts by what they are put these in two new places rather
        /// than one: the drawings are `EffectPackets`, the skeleton is a view (docs/adr/0013).
        /// </summary>
        [Fact]
        public void TheEffectDrawingsAreOnlyNamedByEffectPackets()
        {
            var expected = new Dictionary<string, string[]>
            {
                ["ObjectEffect"] = Effects,
                ["MapEffect"] = Effects,
                ["DamageIndicator"] = Effects,
                ["ObjectProjectile"] = Effects,
                ["ObjectHarvest"] = Views,
                ["ObjectHarvested"] = Views,
            };

            AssertNamedOnlyBy(expected);
        }

        /// <summary>
        /// Fails when a file names one of <paramref name="expected"/> that the list does not allow, and
        /// when an allowed file stops naming one. One entry per file and type: the family has one seam,
        /// and this is where it says which file that is.
        /// </summary>
        private static void AssertNamedOnlyBy(Dictionary<string, string[]> expected)
        {
            var actual = new List<string>();

            foreach (var path in Directory.EnumerateFiles(Path.Combine(Root(), "Server"), "*.cs", SearchOption.AllDirectories))
            {
                if (path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)) continue;
                if (path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)) continue;

                var code = CodeIn(path);

                foreach (var type in expected.Keys)
                {
                    if (Regex.IsMatch(code, @"new\s+(?:S|ServerPackets)\." + Regex.Escape(type) + @"\b"))
                        actual.Add(Path.GetFileName(path) + " (" + type + ")");
                }
            }

            var wanted = expected
                .SelectMany(pair => pair.Value.Select(file => file + " (" + pair.Key + ")"))
                .OrderBy(entry => entry, StringComparer.Ordinal)
                .ToList();

            actual.Sort(StringComparer.Ordinal);

            Assert.Equal(wanted, actual);
        }

        private static readonly string[] Action = { "ActionPackets.cs" };
        private static readonly string[] Presence = { "PresencePackets.cs" };
        private static readonly string[] ItemEffects = { "ItemEffectPresenter.cs" };
        private static readonly string[] Views = { "ViewPresenter.cs" };
        private static readonly string[] State = { "StatePackets.cs" };
        private static readonly string[] Appearance = { "AppearancePackets.cs" };
        private static readonly string[] Npc = { "NpcPackets.cs" };
        private static readonly string[] Stats = { "StatPackets.cs" };
        private static readonly string[] Effects = { "EffectPackets.cs" };

        /// <summary>
        /// Every <c>new S.X</c> in the file, with comments stripped so that a commented-out site does
        /// not count as a live one.
        /// </summary>
        private static HashSet<string> BuiltPacketTypes()
        {
            var code = CodeIn(Source());

            return new HashSet<string>(Regex.Matches(code, @"new\s+(?:S|ServerPackets)\.([A-Za-z_][A-Za-z0-9_]*)")
                .Cast<Match>()
                .Select(match => match.Groups[1].Value));
        }

        /// <summary>
        /// The file with its comments stripped — line and block alike, and not the <c>//</c> inside a
        /// string literal — so a commented-out site does not count as a live one. Block comments
        /// matter here: the one recipe the object model keeps for breaking a mining pick is spelled
        /// out inside one.
        /// </summary>
        private static string CodeIn(string path)
        {
            var code = new StringBuilder();
            var text = File.ReadAllText(path);

            bool inLine = false, inBlock = false, inVerbatim = false, inLiteral = false, inCharacter = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                char next = i + 1 < text.Length ? text[i + 1] : '\0';

                if (inLine)
                {
                    if (c == '\n') { inLine = false; code.Append(c); }
                    continue;
                }

                if (inBlock)
                {
                    if (c == '*' && next == '/') { inBlock = false; i++; }
                    else if (c == '\n') code.Append(c);
                    continue;
                }

                if (inVerbatim)
                {
                    code.Append(c);

                    if (c != '"') continue;

                    if (next == '"') { code.Append(next); i++; }
                    else inVerbatim = false;

                    continue;
                }

                if (inLiteral)
                {
                    code.Append(c);

                    if (c == '\\') { if (next != '\0') { code.Append(next); i++; } }
                    else if (c == '"') inLiteral = false;

                    continue;
                }

                if (inCharacter)
                {
                    code.Append(c);

                    if (c == '\\') { if (next != '\0') { code.Append(next); i++; } }
                    else if (c == '\'') inCharacter = false;

                    continue;
                }

                if (c == '/' && next == '/') { inLine = true; i++; continue; }
                if (c == '/' && next == '*') { inBlock = true; i++; continue; }
                if (c == '@' && next == '"') { inVerbatim = true; code.Append(c).Append(next); i++; continue; }
                if (c == '"') { inLiteral = true; code.Append(c); continue; }
                if (c == '\'') { inCharacter = true; code.Append(c); continue; }

                code.Append(c);
            }

            return code.ToString();
        }

        private static string Source()
        {
            return Path.Combine(Root(), "Server", "MirObjects", "PlayerObject.cs");
        }

        private static string Root()
        {
            var root = Directory.GetParent(AppContext.BaseDirectory);

            while (root != null && !File.Exists(Path.Combine(root.FullName, "Legend of Mir.sln"))) root = root.Parent;

            if (root == null) throw new InvalidOperationException("Could not find the repository root from " + AppContext.BaseDirectory);

            return root.FullName;
        }
    }
}
