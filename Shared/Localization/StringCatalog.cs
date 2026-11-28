using System.Text.Json;

namespace Shared.Localization
{
    public enum LocalizationProblemKind
    {
        FileMissing,
        Unreadable,
        MissingValue,
        UnusedValue,
        PlaceholderWithoutArguments,
        PlaceholderArgumentMismatch,
        LocalePlaceholderDrift
    }

    public sealed class LocalizationProblem
    {
        public LocalizationProblemKind Kind { get; init; }
        public string Key { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;

        public override string ToString() => $"{Kind}: {Key}{(Detail.Length == 0 ? string.Empty : " - " + Detail)}";
    }

    public sealed class CatalogLoadResult
    {
        public CatalogLoadResult(TextMap map, IReadOnlyList<LocalizationProblem> problems, bool loaded)
        {
            Map = map;
            Problems = problems;
            Loaded = loaded;
        }

        public TextMap Map { get; }
        public IReadOnlyList<LocalizationProblem> Problems { get; }
        public bool Loaded { get; }
    }

    /// <summary>
    /// The one place that turns a locale file into values. Pure: it reads no statics and writes
    /// no files. Missing keys, unused keys and placeholder drift come back as problems instead of
    /// being repaired or swallowed. See docs/adr/0001-localization-single-source.md.
    /// </summary>
    public static class StringCatalog
    {
        public static CatalogLoadResult LoadFile(string path, IReadOnlyCollection<string> requiredKeys)
        {
            if (!File.Exists(path))
            {
                return new CatalogLoadResult(
                    new TextMap(),
                    new[] { new LocalizationProblem { Kind = LocalizationProblemKind.FileMissing, Key = path, Detail = "no locale file; every string falls back to its key name" } },
                    false);
            }

            try
            {
                return Load(requiredKeys, File.ReadAllText(path));
            }
            catch (Exception ex)
            {
                return new CatalogLoadResult(
                    new TextMap(),
                    new[] { new LocalizationProblem { Kind = LocalizationProblemKind.Unreadable, Key = path, Detail = ex.Message } },
                    false);
            }
        }

        public static CatalogLoadResult Load(IReadOnlyCollection<string> requiredKeys, string json)
        {
            var problems = new List<LocalizationProblem>();

            TextMap map;
            try
            {
                map = JsonSerializer.Deserialize<TextMap>(json) ?? new TextMap();
            }
            catch (Exception ex)
            {
                return new CatalogLoadResult(
                    new TextMap(),
                    new[] { new LocalizationProblem { Kind = LocalizationProblemKind.Unreadable, Key = "json", Detail = ex.Message } },
                    false);
            }

            map.Text ??= new Dictionary<string, string>();
            map.Enum ??= new Dictionary<string, string>();

            var required = new HashSet<string>(requiredKeys, StringComparer.Ordinal);

            foreach (var key in required)
            {
                if (!map.Text.ContainsKey(key))
                {
                    problems.Add(new LocalizationProblem
                    {
                        Kind = LocalizationProblemKind.MissingValue,
                        Key = key,
                        Detail = "no value in this locale; the key name will be shown"
                    });
                }
            }

            foreach (var key in map.Text.Keys.Where(k => !required.Contains(k)).ToList())
            {
                problems.Add(new LocalizationProblem
                {
                    Kind = LocalizationProblemKind.UnusedValue,
                    Key = key,
                    Detail = "not a member of the key list; dropped"
                });
                map.Text.Remove(key);
            }

            map.RebuildPlaceholderIndex();
            return new CatalogLoadResult(map, problems, true);
        }

        /// <summary>
        /// Compares placeholder positions between two locales of the same key list. A locale that
        /// drops or adds a {n} still loads, but the difference is worth reporting.
        /// </summary>
        public static IReadOnlyList<LocalizationProblem> ComparePlaceholders(TextMap reference, TextMap other, string referenceName, string otherName)
        {
            var problems = new List<LocalizationProblem>();
            if (reference?.Text == null || other?.Text == null) return problems;

            foreach (var pair in other.Text)
            {
                if (!reference.Text.TryGetValue(pair.Key, out var referenceValue)) continue;

                var expected = PlaceholderPositions(referenceValue);
                var actual = PlaceholderPositions(pair.Value);
                if (expected.SetEquals(actual)) continue;

                problems.Add(new LocalizationProblem
                {
                    Kind = LocalizationProblemKind.LocalePlaceholderDrift,
                    Key = pair.Key,
                    Detail = $"{referenceName} uses [{string.Join(",", expected.OrderBy(i => i))}], {otherName} uses [{string.Join(",", actual.OrderBy(i => i))}]"
                });
            }

            return problems;
        }

        /// <summary>Highest {n} index present in a template, or -1 when it has no placeholders.</summary>
        public static int MaxPlaceholderIndex(string template)
        {
            var positions = PlaceholderPositions(template);
            return positions.Count == 0 ? -1 : positions.Max();
        }

        public static HashSet<int> PlaceholderPositions(string template)
        {
            var positions = new HashSet<int>();
            if (string.IsNullOrEmpty(template)) return positions;

            for (var i = 0; i < template.Length; i++)
            {
                if (template[i] != '{') continue;
                if (i + 1 < template.Length && template[i + 1] == '{') { i++; continue; }

                var close = template.IndexOf('}', i + 1);
                if (close < 0) break;

                var inner = template.Substring(i + 1, close - i - 1);
                if (int.TryParse(inner, out var index)) positions.Add(index);

                i = close;
            }

            return positions;
        }
    }
}
