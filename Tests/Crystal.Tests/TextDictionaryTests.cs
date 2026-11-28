using Shared.Localization;
using System.Text.Json;
using Xunit;

namespace Crystal.Tests
{
    public class TextDictionaryTests
    {
        private const string Sample = "{\"Cancel\":\"取消\",\"Players: {0}\":\"玩家人数：{0}\"}";

        [Fact]
        public void Translate_KnownKey_ReturnsTranslation()
        {
            var dictionary = TextDictionary.Parse(Sample);

            Assert.Equal("取消", dictionary.Translate("Cancel"));
        }

        [Fact]
        public void Translate_UnknownKey_ReturnsEnglishInsteadOfBlank()
        {
            var dictionary = TextDictionary.Parse(Sample);

            Assert.Equal("Reload", dictionary.Translate("Reload"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void Translate_EmptyInput_IsPassedThrough(string value)
        {
            Assert.Equal(value, TextDictionary.Parse(Sample).Translate(value));
        }

        [Fact]
        public void Parse_MalformedJson_IsEmptyAndDoesNotThrow()
        {
            var dictionary = TextDictionary.Parse("{ not json");

            Assert.Equal(0, dictionary.Count);
            Assert.Equal("Cancel", dictionary.Translate("Cancel"));
        }

        [Fact]
        public void LoadFile_MissingFile_IsEmptyAndIsNotCreated()
        {
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");

            var dictionary = TextDictionary.LoadFile(path);

            Assert.Equal(0, dictionary.Count);
            Assert.False(File.Exists(path));
        }

        [Fact]
        public void Format_UsesTranslationThenSubstitutesArguments()
        {
            var dictionary = TextDictionary.Parse(Sample);

            Assert.Equal("玩家人数：7", dictionary.Format("Players: {0}", 7));
        }

        [Fact]
        public void Format_TooFewArguments_ReturnsTranslatedTemplateInsteadOfThrowing()
        {
            var dictionary = TextDictionary.Parse("{\"a {0} b {1}\":\"甲 {0} 乙 {1}\"}");

            Assert.Equal("甲 {0} 乙 {1}", dictionary.Format("a {0} b {1}", 1));
        }

        [Fact]
        public void RealGuiLocale_CoversEveryDesignedString()
        {
            var locale = LoadGuiLocale();
            var missing = new List<string>();

            foreach (var path in DesignedStringSources())
            {
                foreach (var text in LiteralStrings(File.ReadAllText(path), path.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase)))
                {
                    if (!locale.ContainsKey(text)) missing.Add(Path.GetFileName(path) + " :: " + text);
                }
            }

            Assert.True(missing.Count == 0, "untranslated GUI text:\n" + string.Join("\n", missing.Distinct()));
        }

        [Fact]
        public void EveryFormTranslatesItselfOnConstruction()
        {
            var unhooked = new List<string>();

            foreach (var path in CodeFiles())
            {
                var source = File.ReadAllText(path);
                var constructors = System.Text.RegularExpressions.Regex.Matches(source, @"InitializeComponent\(\);").Count;
                var hooks = System.Text.RegularExpressions.Regex.Matches(source, @"GuiText\.Apply\(this\);").Count;

                if (constructors != hooks) unhooked.Add($"{Path.GetFileName(path)}: {constructors} constructor(s), {hooks} hook(s)");
            }

            Assert.True(unhooked.Count == 0, "forms without GuiText.Apply:\n" + string.Join("\n", unhooked));
        }

        [Fact]
        public void NoMessageBoxShowsAnEnglishLiteral()
        {
            var raw = new List<string>();

            foreach (var path in CodeFiles())
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(path), @"MessageBox\.Show\(\s*""")) raw.Add(Path.GetFileName(path));
            }

            Assert.True(raw.Count == 0, "message boxes that skip translation:\n" + string.Join("\n", raw));
        }

        [Fact]
        public void RealGuiLocale_HasNoDuplicateKeys()        {
            var root = FindRepoRoot();
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Server.MirForms", "Localization", "Gui.Chinese.json")));

            var keys = document.RootElement.EnumerateObject().Select(p => p.Name).ToList();

            Assert.Equal(keys.Count, keys.Distinct().Count());
        }

        [Fact]
        public void RealGuiLocale_AddsNoPlaceholderTheEnglishSideDoesNotHave()
        {
            var root = FindRepoRoot();
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Server.MirForms", "Localization", "Gui.Chinese.json")));

            var drifted = document.RootElement.EnumerateObject()
                .Where(p => StringCatalog.MaxPlaceholderIndex(p.Value.GetString()) > StringCatalog.MaxPlaceholderIndex(p.Name))
                .Select(p => p.Name)
                .ToList();

            Assert.True(drifted.Count == 0, "translation invents placeholders: " + string.Join(", ", drifted));
        }

        private static Dictionary<string, string> LoadGuiLocale()
        {
            var path = Path.Combine(FindRepoRoot(), "Server.MirForms", "Localization", "Gui.Chinese.json");
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
        }

        /// <summary>Every designer and code file under the server GUI that can carry a caption.</summary>
        private static IEnumerable<string> DesignedStringSources()
        {
            return Directory.EnumerateFiles(GuiRoot(), "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.Contains(@"\obj\") && !path.Contains(@"\bin\"));
        }

        /// <summary>The hand-written code files, i.e. everything except designer output.</summary>
        private static IEnumerable<string> CodeFiles()
        {
            return DesignedStringSources()
                .Where(path => !path.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase));
        }

        private static string GuiRoot()
        {
            return Path.Combine(FindRepoRoot(), "Server.MirForms");
        }

        /// <summary>
        /// Pulls the literals a form paints: Text assignments in the designer, and the literal passed
        /// to GuiText.T in code.
        /// </summary>
        private static IEnumerable<string> LiteralStrings(string source, bool designer)
        {
            var pattern = designer
                ? @"\.?Text\s*=\s*""((?:[^""\\]|\\.)*)"""
                : @"GuiText\.T\(\s*""((?:[^""\\]|\\.)*)""";

            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(source, pattern))
            {
                var value = Unescape(match.Groups[1].Value);

                if (!designer || IsPaintedText(value)) yield return value;
            }
        }

        private static bool IsPaintedText(string value)
        {
            return System.Text.RegularExpressions.Regex.IsMatch(value, "[A-Za-z]{2,}")
                && !System.Text.RegularExpressions.Regex.IsMatch(value, "^[a-zA-Z]+[0-9]+$")
                && !value.StartsWith("$");
        }

        private static string Unescape(string value)
        {
            return value.Replace("\\r", "\r").Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\\"", "\"").Replace("\\\\", "\\");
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
