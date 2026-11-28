using System.Text.Json;

namespace Shared.Localization
{
    /// <summary>
    /// A flat English-to-translation dictionary for text that is written as a literal in source,
    /// such as the WinForms designer. Keys are the literals themselves, so the designer files stay
    /// the single source of truth: an untranslated string falls back to English, and an unreadable
    /// dictionary degrades to no translation at all. See
    /// docs/adr/0006-server-gui-localization.md.
    /// </summary>
    public sealed class TextDictionary
    {
        public static TextDictionary Empty { get; } = new TextDictionary(new Dictionary<string, string>(StringComparer.Ordinal));

        private readonly Dictionary<string, string> _entries;

        private TextDictionary(Dictionary<string, string> entries)
        {
            _entries = entries;
        }

        public int Count => _entries.Count;

        public IReadOnlyCollection<string> Keys => _entries.Keys;

        /// <summary>Parses <c>{"English": "translation"}</c>. Malformed JSON yields <see cref="Empty"/>.</summary>
        public static TextDictionary Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return Empty;

            try
            {
                var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                if (entries == null) return Empty;

                return new TextDictionary(new Dictionary<string, string>(entries, StringComparer.Ordinal));
            }
            catch (JsonException)
            {
                return Empty;
            }
        }

        public static TextDictionary LoadFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return Empty;

            try
            {
                return Parse(File.ReadAllText(path));
            }
            catch (IOException)
            {
                return Empty;
            }
        }

        /// <summary>The translation, or the original English when there is no entry for it.</summary>
        public string Translate(string english)
        {
            if (string.IsNullOrEmpty(english)) return english;

            return _entries.TryGetValue(english, out var translation) ? translation : english;
        }

        /// <summary>Translates a template, then formats it. A bad template returns untranslated text.</summary>
        public string Format(string template, params object[] arguments)
        {
            var translated = Translate(template);
            if (translated == null || arguments == null || arguments.Length == 0) return translated;

            try
            {
                return string.Format(translated, arguments);
            }
            catch (FormatException)
            {
                return translated;
            }
        }
    }
}
