using System.Text.RegularExpressions;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// The map object model reads its clock and its random source from the injected
    /// <see cref="Server.MirEnvir.IWorldContext"/> now, not from the static server. A few places
    /// cannot: a static method has no instance to hold a context, and a field initializer runs
    /// before the constructor assigns one. Those are listed here by name, so the migration cannot
    /// quietly regress and the list can only shrink.
    /// </summary>
    public class WorldContextMigrationTests
    {
        private static readonly string[] StillStatic =
        {
            "NPCSegment.cs",
            "PlayerObject.cs",
            "GuildObject.cs",
            "ConquestObject.cs",
            "DelayedAction.cs",
            "NPCScript.cs",
            "PowerBead.cs",
        };

        /// <summary>Matches <c>Envir.Time</c>, <c>Envir.Now</c> and <c>Envir.Random</c> but not <c>Envir.Timers</c> or <c>Envir.RandomomRange</c>.</summary>
        private static readonly Regex StaticRead = new Regex(@"(?<![\w.])Envir\.(Time|Now|Random)\b", RegexOptions.Compiled);

        [Fact]
        public void OnlyTheKnownFilesReadTheStaticClockOrRandom()
        {
            var offenders = new List<string>();

            foreach (var path in Sources())
            {
                var hits = StaticRead.Matches(File.ReadAllText(path)).Count;
                if (hits > 0 && !StillStatic.Contains(Path.GetFileName(path))) offenders.Add(Path.GetFileName(path) + " (" + hits + ")");
            }

            Assert.True(offenders.Count == 0, "these files should be reading Context instead:\n" + string.Join("\n", offenders));
        }

        [Fact]
        public void TheAllowListHasNoStaleEntries()
        {
            var stale = new List<string>();

            foreach (var name in StillStatic)
            {
                var path = Sources().FirstOrDefault(candidate => Path.GetFileName(candidate) == name);
                if (path == null) stale.Add(name + " (file gone)");
                else if (StaticRead.Matches(File.ReadAllText(path)).Count == 0) stale.Add(name + " (migrated, remove it)");
            }

            Assert.True(stale.Count == 0, "stale entries in StillStatic:\n" + string.Join("\n", stale));
        }

        private static IEnumerable<string> Sources()
        {
            var root = Directory.GetParent(AppContext.BaseDirectory);

            while (root != null && !File.Exists(Path.Combine(root.FullName, "Legend of Mir.sln"))) root = root.Parent;

            if (root == null) throw new InvalidOperationException("Could not find the repository root from " + AppContext.BaseDirectory);

            return Directory.EnumerateFiles(Path.Combine(root.FullName, "Server", "MirObjects"), "*.cs", SearchOption.AllDirectories);
        }
    }
}
