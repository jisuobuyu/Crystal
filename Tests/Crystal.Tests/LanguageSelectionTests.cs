using Server;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// docs/adr/0006: the config window offers the languages the localization directory actually
    /// contains, so a new locale needs no code change; a configured language whose file is missing is
    /// still kept, so the current choice cannot silently drop out of the list.
    /// </summary>
    public class LanguageSelectionTests
    {
        [Fact]
        public void TheDirectoryIsTheLanguageList()
        {
            var directory = NewDirectory();

            try
            {
                File.WriteAllText(Path.Combine(directory, "Chinese.json"), "{}");
                File.WriteAllText(Path.Combine(directory, "English.json"), "{}");
                File.WriteAllText(Path.Combine(directory, "Gui.Chinese.json"), "{}");
                File.WriteAllText(Path.Combine(directory, "Gui.English.json"), "{}");
                File.WriteAllText(Path.Combine(directory, "notes.txt"), "");

                Assert.Equal(new[] { "Chinese", "English" }, Settings.AvailableLanguages(directory, "English"));
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void AConfiguredLanguageWithNoFileIsStillOffered()
        {
            var directory = NewDirectory();

            try
            {
                File.WriteAllText(Path.Combine(directory, "Chinese.json"), "{}");

                Assert.Equal(new[] { "Klingon", "Chinese" }, Settings.AvailableLanguages(directory, "Klingon"));
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void AMissingDirectoryFallsBackToTheConfiguredLanguage()
        {
            var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

            Assert.Equal(new[] { "Chinese" }, Settings.AvailableLanguages(missing, "Chinese"));
        }

        private static string NewDirectory()
        {
            var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return directory;
        }
    }
}
