using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Server.MirObjects
{
    /// <summary>
    /// Walks the <c>&lt;$ITEM:1&gt;</c> style links in authored text and reports each one, without
    /// rewriting the text. The line travels to the client as written and the client resolves the
    /// name from its own tables, so there is exactly one link encoding. See
    /// docs/adr/0004-dialogue-grammar-in-one-parser.md.
    /// </summary>
    public static class EntityLinkScanner
    {
        private static readonly Regex LinkRegex = new Regex(@"\<\$(?<type>MONSTER|NPC|ITEM):(?<idx>\d+)\>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Reports every link in <paramref name="text"/>; the text itself is untouched.</summary>
        public static void Scan(string text, Action<string, int> linkFound)
        {
            if (string.IsNullOrEmpty(text) || linkFound == null) return;
            if (!text.Contains("<$")) return;

            foreach (Match match in LinkRegex.Matches(text))
            {
                if (!int.TryParse(match.Groups["idx"].Value, out int index)) continue;

                linkFound(match.Groups["type"].Value.ToUpperInvariant(), index);
            }
        }

        public static void Scan(IEnumerable<string> lines, Action<string, int> linkFound)
        {
            if (lines == null) return;

            foreach (var line in lines) Scan(line, linkFound);
        }
    }
}
