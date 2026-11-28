using System.Text.RegularExpressions;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// Bulk rewrites in this repo are done by generating a replacement and letting the compiler
    /// arbitrate. The compiler cannot see the difference between a helper that forwards its work and
    /// a helper that calls itself, and a self-call is a legal method body — so five of them shipped:
    /// <c>BroadcastAttack</c>, <c>BroadcastRangeAttack</c>, <c>BroadcastRemove</c>,
    /// <c>BroadcastDied</c> and <c>BroadcastTurn</c>. Each one stacks over the first time it runs, and
    /// none of them failed a build or a test.
    /// </summary>
    /// <remarks>
    /// The check looks for the exact shape that defect leaves behind: a one-statement body that calls
    /// the method it belongs to and passes its own parameters through unchanged. A legitimate
    /// delegation always passes something it computed, so it cannot match.
    /// </remarks>
    public class SelfRecursionTests
    {
        private static readonly Regex OneStatementSelfCall = new Regex(
            @"(?ms)^[ \t]*(?:public|private|protected|internal)[^\r\n{;=]*?\b(?<name>\w+)\s*\((?<params>[^)]*)\)\s*\r?\n[ \t]*\{[ \t]*\r?\n[ \t]*(?<inner>\k<name>)\s*\((?<args>[^;]*)\)\s*;[ \t]*\r?\n[ \t]*\}",
            RegexOptions.Compiled);

        [Fact]
        public void NoMethodIsJustACallToItself()
        {
            var offenders = new List<string>();

            foreach (var path in Sources())
            {
                foreach (Match match in OneStatementSelfCall.Matches(File.ReadAllText(path)))
                {
                    if (PassesItsOwnParametersThrough(match)) offenders.Add(Path.GetFileName(path) + ": " + match.Groups["name"].Value);
                }
            }

            Assert.True(offenders.Count == 0,
                "these methods only call themselves, which overflows the stack the first time they run:\n" +
                string.Join("\n", offenders));
        }

        /// <summary>
        /// True when every argument is just the parameter of the same position — the signature of a
        /// helper that lost its body, and never of a deliberate recursion.
        /// </summary>
        private static bool PassesItsOwnParametersThrough(Match match)
        {
            var parameters = ParameterNames(match.Groups["params"].Value);
            var arguments = Split(match.Groups["args"].Value);

            if (parameters.Count != arguments.Count) return false;

            for (var i = 0; i < parameters.Count; i++)
            {
                if (parameters[i] != arguments[i]) return false;
            }

            return true;
        }

        /// <summary>The identifier a parameter binds: its name, without the type or the default.</summary>
        private static List<string> ParameterNames(string parameters)
        {
            var names = new List<string>();

            foreach (var parameter in Split(parameters))
            {
                var withoutDefault = parameter.Split('=')[0].Trim();

                if (withoutDefault.Length == 0) continue;

                var words = withoutDefault.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 0) names.Add(words[words.Length - 1]);
            }

            return names;
        }

        private static List<string> Split(string list)
        {
            var parts = new List<string>();

            foreach (var part in list.Split(','))
            {
                var trimmed = part.Trim();
                if (trimmed.Length > 0) parts.Add(trimmed);
            }

            return parts;
        }

        private static IEnumerable<string> Sources()
        {
            var root = Directory.GetParent(AppContext.BaseDirectory);

            while (root != null && !File.Exists(Path.Combine(root.FullName, "Legend of Mir.sln"))) root = root.Parent;

            if (root == null) throw new InvalidOperationException("Could not find the repository root from " + AppContext.BaseDirectory);

            return Directory.EnumerateFiles(root.FullName, "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
                .Where(path => !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar));
        }
    }
}
