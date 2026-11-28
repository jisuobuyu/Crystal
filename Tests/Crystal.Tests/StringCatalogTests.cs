using Shared.Localization;
using Xunit;

namespace Crystal.Tests
{
    public class StringCatalogTests
    {
        private const string ClientJson = "{\"Text\":{\"Skills\":\"技能 ({0})\"},\"Enum\":{}}";

        private static TextMap LoadClientMap(params string[] keys)
        {
            return StringCatalog.Load(keys, ClientJson).Map;
        }

        [Fact]
        public void Load_MissingValue_IsReportedPerKey()
        {
            var result = StringCatalog.Load(new[] { "A", "B" }, "{\"Text\":{\"A\":\"a\"},\"Enum\":{}}");

            Assert.True(result.Loaded);
            var problem = Assert.Single(result.Problems);
            Assert.Equal(LocalizationProblemKind.MissingValue, problem.Kind);
            Assert.Equal("B", problem.Key);
        }

        [Fact]
        public void Load_UnusedValue_IsReportedAndDropped()
        {
            var result = StringCatalog.Load(new[] { "A" }, "{\"Text\":{\"A\":\"a\",\"Z\":\"z\"},\"Enum\":{}}");

            Assert.Contains(result.Problems, p => p.Kind == LocalizationProblemKind.UnusedValue && p.Key == "Z");
            Assert.False(result.Map.Text.ContainsKey("Z"));
            Assert.True(result.Map.Text.ContainsKey("A"));
        }

        [Fact]
        public void Load_ComputesMaxPlaceholderIndexPerKey()
        {
            var result = StringCatalog.Load(
                new[] { "A", "B" },
                "{\"Text\":{\"A\":\"wait {0} then {1}\",\"B\":\"plain\"},\"Enum\":{}}");

            Assert.Equal(1, result.Map.MaxPlaceholderIndex["A"]);
            Assert.Equal(-1, result.Map.MaxPlaceholderIndex["B"]);
        }

        [Fact]
        public void Load_MalformedJson_IsUnreadableAndNotEmpty()
        {
            var result = StringCatalog.Load(new[] { "A" }, "{ this is not json");

            Assert.False(result.Loaded);
            Assert.Equal(LocalizationProblemKind.Unreadable, Assert.Single(result.Problems).Kind);
            Assert.Empty(result.Map.Text);
        }

        [Fact]
        public void LoadFile_MissingFile_IsReportedAndNotCreated()
        {
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");

            var result = StringCatalog.LoadFile(path, new[] { "A" });

            Assert.False(result.Loaded);
            Assert.Equal(LocalizationProblemKind.FileMissing, Assert.Single(result.Problems).Kind);
            Assert.False(File.Exists(path));
        }

        [Fact]
        public void ComparePlaceholders_DetectsLocaleDrift()
        {
            var reference = StringCatalog.Load(new[] { "K" }, "{\"Text\":{\"K\":\"Skills\"},\"Enum\":{}}").Map;
            var other = StringCatalog.Load(new[] { "K" }, "{\"Text\":{\"K\":\"技能 ({0})\"},\"Enum\":{}}").Map;

            var problems = StringCatalog.ComparePlaceholders(reference, other, "English", "Chinese");

            var problem = Assert.Single(problems);
            Assert.Equal(LocalizationProblemKind.LocalePlaceholderDrift, problem.Kind);
            Assert.Equal("K", problem.Key);
        }

        [Fact]
        public void ComparePlaceholders_EquivalentPlaceholders_IsSilent()
        {
            var reference = StringCatalog.Load(new[] { "K" }, "{\"Text\":{\"K\":\"clear {0}\"},\"Enum\":{}}").Map;
            var other = StringCatalog.Load(new[] { "K" }, "{\"Text\":{\"K\":\"清除 {0}\"},\"Enum\":{}}").Map;

            Assert.Empty(StringCatalog.ComparePlaceholders(reference, other, "English", "Chinese"));
        }

        [Fact]
        public void GetLocalization_WithoutArguments_ReportsPlaceholderOnce()
        {
            var map = LoadClientMap("Skills");
            var captured = new List<string>();
            var previous = GameLanguage.ProblemSink;

            try
            {
                GameLanguage.ProblemSink = captured.Add;

                Assert.Equal("技能 ({0})", map.GetLocalization(ClientTextKeys.Skills));
                Assert.Equal("技能 ({0})", map.GetLocalization(ClientTextKeys.Skills));
            }
            finally
            {
                GameLanguage.ProblemSink = previous;
            }

            Assert.Single(captured);
            Assert.Contains("Skills", captured[0]);
        }

        [Fact]
        public void GetLocalization_WithArguments_Formats()
        {
            var map = StringCatalog.Load(
                new[] { "Skills" },
                "{\"Text\":{\"Skills\":\"技能 {0}\"},\"Enum\":{}}").Map;
            var captured = new List<string>();
            var previous = GameLanguage.ProblemSink;

            try
            {
                GameLanguage.ProblemSink = captured.Add;

                Assert.Equal("技能 7", map.GetLocalization(ClientTextKeys.Skills, 7));
            }
            finally
            {
                GameLanguage.ProblemSink = previous;
            }

            Assert.Empty(captured);
        }

        [Fact]
        public void GetLocalization_TooFewArguments_ReturnsTemplateInsteadOfThrowing()
        {
            var map = StringCatalog.Load(
                new[] { "Skills" },
                "{\"Text\":{\"Skills\":\"{0} of {1}\"},\"Enum\":{}}").Map;
            var captured = new List<string>();
            var previous = GameLanguage.ProblemSink;

            try
            {
                GameLanguage.ProblemSink = captured.Add;

                Assert.Equal("{0} of {1}", map.GetLocalization(ClientTextKeys.Skills, 1));
            }
            finally
            {
                GameLanguage.ProblemSink = previous;
            }

            Assert.Single(captured);
        }

        [Fact]
        public void GetLocalization_MissingKey_ReturnsKeyName()
        {
            var map = StringCatalog.Load(new[] { "Groups" }, "{\"Text\":{\"Groups\":\"Groups\"},\"Enum\":{}}").Map;

            Assert.Equal("Skills", map.GetLocalization(ClientTextKeys.Skills));
        }

        [Fact]
        public void MaxPlaceholderIndex_IgnoresEscapedBraces()
        {
            Assert.Equal(-1, StringCatalog.MaxPlaceholderIndex("{{literal}}"));
            Assert.Equal(0, StringCatalog.MaxPlaceholderIndex("{{literal}} {0}"));
        }

        [Fact]
        public void RealLocaleFiles_AreFullyCovered()
        {
            var root = FindRepoRoot();
            var clientDir = Path.Combine(root, "Client", "Localization");
            var clientKeys = Enum.GetNames(typeof(ClientTextKeys));

            foreach (var language in new[] { "English", "Chinese" })
            {
                var result = StringCatalog.LoadFile(Path.Combine(clientDir, language + ".json"), clientKeys);

                Assert.True(result.Loaded, language + " should load");
                Assert.DoesNotContain(result.Problems, p => p.Kind == LocalizationProblemKind.MissingValue);
                Assert.DoesNotContain(result.Problems, p => p.Kind == LocalizationProblemKind.UnusedValue);
            }
        }

        [Fact]
        public void RealLocaleFiles_HaveMatchingPlaceholders()
        {
            var root = FindRepoRoot();
            var clientDir = Path.Combine(root, "Client", "Localization");
            var clientKeys = Enum.GetNames(typeof(ClientTextKeys));

            var english = StringCatalog.LoadFile(Path.Combine(clientDir, "English.json"), clientKeys).Map;
            var chinese = StringCatalog.LoadFile(Path.Combine(clientDir, "Chinese.json"), clientKeys).Map;

            Assert.Empty(StringCatalog.ComparePlaceholders(english, chinese, "English", "Chinese"));
        }

        [Fact]
        public void LoadClientLanguage_PopulatesStaticMapFromFile()
        {
            var root = FindRepoRoot();
            var path = Path.Combine(root, "Client", "Localization", "English.json");
            var captured = new List<string>();
            var previous = GameLanguage.ProblemSink;

            try
            {
                GameLanguage.ProblemSink = captured.Add;
                GameLanguage.LoadClientLanguage(path);
            }
            finally
            {
                GameLanguage.ProblemSink = previous;
            }

            Assert.Empty(captured);
            Assert.Equal(1101, GameLanguage.ClientTextMap.Text.Count);
            Assert.Equal("Skills", GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.Skills));
        }

        [Fact]
        public void LoadServerLanguage_MissingFile_IsReportedWithoutThrowing()
        {
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            var captured = new List<string>();
            var previous = GameLanguage.ProblemSink;

            try
            {
                GameLanguage.ProblemSink = captured.Add;
                GameLanguage.LoadServerLanguage(path);
            }
            finally
            {
                GameLanguage.ProblemSink = previous;
            }

            var report = Assert.Single(captured);
            Assert.Contains("FileMissing", report);
            Assert.False(File.Exists(path));
        }

        private static string FindRepoRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);

            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Legend of Mir.sln"))) return directory.FullName;

                directory = directory.Parent;
            }

            throw new InvalidOperationException("Could not find the repository root from " + AppContext.BaseDirectory);
        }
    }
}
