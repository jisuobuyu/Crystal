using System.Text.RegularExpressions;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// The object model decides what happened; the seams decide what the client is told
    /// (docs/adr/0010, 0011 and 0013). This is the ratchet on that boundary: <c>PlayerObject</c> may
    /// only name the packet types listed below, and every entry has to still be needed, so the list
    /// is only ever able to shrink. It is empty now, which is the point of having it.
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
            var expected = new Dictionary<string, string>
            {
                ["ObjectWalk"] = "ActionPackets.cs",
                ["ObjectRun"] = "ActionPackets.cs",
                ["ObjectTurn"] = "ActionPackets.cs",
                ["ObjectPushed"] = "ActionPackets.cs",
                ["ObjectBackStep"] = "ActionPackets.cs",
                ["UserBackStep"] = "ActionPackets.cs",
                ["ObjectDash"] = "ActionPackets.cs",
                ["UserDash"] = "ActionPackets.cs",
                ["ObjectDashFail"] = "ActionPackets.cs",
                ["UserDashFail"] = "ActionPackets.cs",
                ["ObjectDashAttack"] = "ActionPackets.cs",
                ["UserDashAttack"] = "ActionPackets.cs",
                ["ObjectAttack"] = "ActionPackets.cs",
                ["ObjectRangeAttack"] = "ActionPackets.cs",
                ["Struck"] = "ActionPackets.cs",
                ["ObjectStruck"] = "ActionPackets.cs",
                ["ObjectMagic"] = "ActionPackets.cs",
                ["Magic"] = "ActionPackets.cs",
                ["MagicCast"] = "ActionPackets.cs",
                ["ObjectDied"] = "PresencePackets.cs",
                ["ObjectRevived"] = "PresencePackets.cs",
                ["UserLocation"] = "PresencePackets.cs",
                ["ObjectRemove"] = "PresencePackets.cs",
                ["ObjectShow"] = "PresencePackets.cs",
                ["ObjectHide"] = "PresencePackets.cs",
                ["ObjectTeleportIn"] = "PresencePackets.cs",
                ["ObjectTeleportOut"] = "PresencePackets.cs",
            };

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
                .Select(pair => pair.Value + " (" + pair.Key + ")")
                .OrderBy(entry => entry, StringComparer.Ordinal)
                .ToList();

            actual.Sort(StringComparer.Ordinal);

            Assert.Equal(wanted, actual);
        }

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

        /// <summary>The file with its comments stripped, so a commented-out site does not count.</summary>
        private static string CodeIn(string path)
        {
            return string.Join("\n", File.ReadAllLines(path)
                .Where(line => !line.TrimStart().StartsWith("//"))
                .Select(line => line.Split(new[] { "//" }, StringSplitOptions.None)[0]));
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
