using System;
using System.Collections.Generic;
using Shared.Dialogue;

namespace Server.MirObjects
{
    /// <summary>
    /// Walks the <c>&lt;$ITEM:1&gt;</c> links in authored text and reports each one, without rewriting
    /// the text. The line travels to the client as written and the client resolves the name from its
    /// own tables, so there is exactly one link encoding. See
    /// docs/adr/0004-dialogue-grammar-in-one-parser.md.
    /// </summary>
    /// <remarks>
    /// Only the <c>&lt;$TYPE:n&gt;</c> spelling needs this: it carries no name, so the client has to
    /// be told what the entity is before it can draw the link. The <c>[TYPE:n|Name]</c> spelling
    /// carries the name the author wrote, and the server has never resolved those links. The grammar
    /// itself lives in <see cref="DialogueLineParser"/>; this class only decides which links get
    /// resolved.
    /// </remarks>
    public static class EntityLinkScanner
    {
        /// <summary>Reports every resolvable link in <paramref name="text"/>; the text is untouched.</summary>
        public static void Scan(string text, Action<string, int> linkFound)
        {
            if (string.IsNullOrEmpty(text) || linkFound == null) return;
            if (!text.Contains("<$")) return;

            foreach (var segment in DialogueLineParser.Parse(text))
            {
                if (segment.Kind != DialogueSegmentKind.EntityLink) continue;

                // The spellings are told apart by their source text: the bracket form has no name to
                // resolve, which is exactly why the server leaves it alone.
                if (!segment.RawText.StartsWith("<$", StringComparison.Ordinal)) continue;

                if (!int.TryParse(segment.LinkIdx, out int index)) continue;

                linkFound(segment.LinkType, index);
            }
        }

        public static void Scan(IEnumerable<string> lines, Action<string, int> linkFound)
        {
            if (lines == null) return;

            foreach (var line in lines) Scan(line, linkFound);
        }
    }
}
