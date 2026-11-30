using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// docs/adr/0004 says the dialogue markup grammar is written in one parser. It was not: when the
    /// quest window moved onto the parser, the notice window and an unused scrolling label still
    /// matched the same colour, url and action patterns themselves, and the server's script parser
    /// kept its own copy of the button regex. Those are gone now, so this is the ratchet that keeps
    /// the grammar from quietly growing another owner.
    /// </summary>
    /// <remarks>
    /// The chat item link (<c>&lt;name/uniqueId&gt;</c>) is deliberately not this grammar: its payload
    /// is an item id, it has no action marker, and the chat window renders it. The check below is
    /// built so that construct does not trip it.
    /// </remarks>
    public class DialogueGrammarOwnershipTests
    {
        [Fact]
        public void TheDialogueGrammarIsOnlyWrittenInTheParser()
        {
            var offenders = new List<string>();

            foreach (var path in Sources())
            {
                var lines = File.ReadAllLines(path);

                for (var i = 0; i < lines.Length; i++)
                {
                    var code = CodeIn(lines[i]);

                    if (!code.Contains("Regex", StringComparison.Ordinal)) continue;
                    if (!LooksLikeDialogueGrammar(code)) continue;

                    offenders.Add(Path.GetFileName(path) + ":" + (i + 1) + ": " + code.Trim());
                }
            }

            Assert.True(offenders.Count == 0,
                "the dialogue markup grammar is matched outside Shared/Dialogue " +
                "(docs/adr/0004-dialogue-grammar-in-one-parser.md):\n" + string.Join("\n", offenders));
        }

        /// <summary>
        /// The grammar's three constructs each need a slash and each carries something the others do
        /// not: a colour run opens with <c>{</c>, a url's group starts with <c>\(</c>, and an action
        /// marker has <c>/@</c> (or <c>/\@</c>) in the pattern. Entity links name their type instead.
        /// A chat item link has a slash and none of those, so it stays out of this check. The <c>@</c>
        /// alone cannot be the test: every verbatim string in this file would match.
        /// </summary>
        private static bool LooksLikeDialogueGrammar(string code)
        {
            if (code.Contains("ITEM", StringComparison.Ordinal) ||
                code.Contains("NPC", StringComparison.Ordinal) ||
                code.Contains("MONSTER", StringComparison.Ordinal))
                return true;

            if (!code.Contains('/')) return false;

            return code.Contains("/@") || code.Contains("/\\@") || code.Contains('{') || code.Contains(@"\(");
        }

        /// <summary>The line without its trailing comment, so a commented-out copy does not count.</summary>
        private static string CodeIn(string line)
        {
            return line.Split(new[] { "//" }, StringSplitOptions.None)[0];
        }

        private static IEnumerable<string> Sources()
        {
            var root = Root();

            foreach (var folder in new[] { "Client", "Server", "Shared" })
            {
                foreach (var path in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
                {
                    if (path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)) continue;
                    if (path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)) continue;
                    if (path.Contains(Path.DirectorySeparatorChar + "Dialogue" + Path.DirectorySeparatorChar)) continue;

                    yield return path;
                }
            }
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
