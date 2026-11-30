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
        /// Every <c>new S.X</c> in the file, with comments stripped so that a commented-out site does
        /// not count as a live one.
        /// </summary>
        private static HashSet<string> BuiltPacketTypes()
        {
            var code = string.Join("\n", File.ReadAllLines(Source())
                .Where(line => !line.TrimStart().StartsWith("//"))
                .Select(line => line.Split(new[] { "//" }, StringSplitOptions.None)[0]));

            return new HashSet<string>(Regex.Matches(code, @"new\s+(?:S|ServerPackets)\.([A-Za-z_][A-Za-z0-9_]*)")
                .Cast<Match>()
                .Select(match => match.Groups[1].Value));
        }

        private static string Source()
        {
            var root = Directory.GetParent(AppContext.BaseDirectory);

            while (root != null && !File.Exists(Path.Combine(root.FullName, "Legend of Mir.sln"))) root = root.Parent;

            if (root == null) throw new InvalidOperationException("Could not find the repository root from " + AppContext.BaseDirectory);

            return Path.Combine(root.FullName, "Server", "MirObjects", "PlayerObject.cs");
        }
    }
}
