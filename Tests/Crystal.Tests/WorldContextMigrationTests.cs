using System.Text.RegularExpressions;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// The map object model reads the world through the injected
    /// <see cref="Server.MirEnvir.IWorldContext"/> now, not through the static server. These tests
    /// are the ratchet: the static server may only be named in the handful of places that have no
    /// instance to hold a context, and that set can only shrink.
    /// </summary>
    public class WorldContextMigrationTests
    {
        /// <summary>
        /// Files that may still name the running server, and the reason each one has no alternative.
        /// Remove an entry the moment its file stops naming the server — the staleness check fails
        /// otherwise, which is what keeps this list honest.
        /// </summary>
        private static readonly Dictionary<string, string> RunningServerAllowed = new Dictionary<string, string>
        {
            ["MapObject.cs"] = "the parameterless base constructor falls back to the running server",
            ["GuildObject.cs"] = "the parameterless guild constructor does the same",
            ["ConquestObject.cs"] = "the parameterless conquest constructor does the same",
            ["NPCSegment.cs"] = "its field initializer runs before a constructor can inject a context",
            ["PlayerObject.cs"] = "CanCreateHero validates a client packet against live connection state",
        };

        /// <summary>Matches <c>Envir.Time</c>, <c>Envir.Now</c> and <c>Envir.Random</c> but not <c>Envir.Timers</c> or <c>Envir.RandomomRange</c>.</summary>
        private static readonly Regex StaticClockOrRandom = new Regex(@"(?<![\w.])Envir\.(Time|Now|Random)\b", RegexOptions.Compiled);

        /// <summary>Matches the bare identifier <c>Envir</c>, i.e. any static access at all.</summary>
        private static readonly Regex BareEnvir = new Regex(@"(?<![.\w])Envir\b", RegexOptions.Compiled);

        /// <summary>Matches a deliberate fallback to the running server.</summary>
        private static readonly Regex RunningServer = new Regex(@"MirEnvir\.Envir\.Main\b", RegexOptions.Compiled);

        [Fact]
        public void NoObjectModelFileReadsTheStaticClockOrRandom()
        {
            var offenders = Sources()
                .Select(path => new { Name = Path.GetFileName(path), Hits = ReadCode(path) })
                .Select(file => new { file.Name, Hits = StaticClockOrRandom.Matches(file.Hits).Count })
                .Where(file => file.Hits > 0)
                .Select(file => file.Name + " (" + file.Hits + ")")
                .ToList();

            Assert.True(offenders.Count == 0, "these files should be reading Context instead:\n" + string.Join("\n", offenders));
        }

        /// <summary>
        /// The stronger form: not one file reaches for a static member of the server by name. Every
        /// read goes through <c>Context</c>, which is what makes the object model testable.
        /// </summary>
        [Fact]
        public void NoObjectModelFileReadsTheStaticServer()
        {
            var offenders = Sources()
                .Select(path => new { Name = Path.GetFileName(path), Code = ReadCode(path) })
                .Select(file => new { file.Name, Hits = BareEnvir.Matches(file.Code).Count })
                .Where(file => file.Hits > 0)
                .Select(file => file.Name + " (" + file.Hits + ")")
                .ToList();

            Assert.True(offenders.Count == 0, "these files should be reading Context instead:\n" + string.Join("\n", offenders));
        }

        [Fact]
        public void TheRunningServerIsOnlyNamedWhereItIsTheDefault()
        {
            var strays = new List<string>();

            foreach (var path in Sources())
            {
                var name = Path.GetFileName(path);
                var hits = RunningServer.Matches(ReadCode(path)).Count;

                if (hits > 0 && !RunningServerAllowed.ContainsKey(name)) strays.Add(name + " (" + hits + ")");
            }

            Assert.True(strays.Count == 0,
                "these files name the running server without a documented reason; inject a context instead:\n" +
                string.Join("\n", strays));
        }

        [Fact]
        public void TheAllowListHasNoStaleEntries()
        {
            var stale = new List<string>();
            var sources = Sources().ToList();

            foreach (var entry in RunningServerAllowed)
            {
                var path = sources.FirstOrDefault(candidate => Path.GetFileName(candidate) == entry.Key);

                if (path == null) stale.Add(entry.Key + " (file gone)");
                else if (RunningServer.Matches(ReadCode(path)).Count == 0) stale.Add(entry.Key + " (migrated, remove it)");
            }

            Assert.True(stale.Count == 0, "stale entries in RunningServerAllowed:\n" + string.Join("\n", stale));
        }

        /// <summary>
        /// A file's code with comments and <c>using</c> directives stripped, so a mention in prose
        /// never counts as a read.
        /// </summary>
        private static string ReadCode(string path)
        {
            var lines = File.ReadAllLines(path)
                .Where(line => !line.TrimStart().StartsWith("//"))
                .Where(line => !line.TrimStart().StartsWith("using "))
                .Select(line => line.Split(new[] { "//" }, StringSplitOptions.None)[0]);

            return string.Join("\n", lines);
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
