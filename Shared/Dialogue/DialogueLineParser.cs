using System.Text.RegularExpressions;

namespace Shared.Dialogue
{
    public enum DialogueSegmentKind
    {
        Text,
        Action,
        Url,
        EntityLink,
        BigButton
    }

    /// <summary>
    /// One run of a dialogue line: plain text, an inline action link, a url link, a reference to an
    /// item/monster/npc, or a big-button directive. The grammar is defined here and nowhere else.
    /// </summary>
    public sealed class DialogueSegment
    {
        public DialogueSegmentKind Kind { get; init; }
        public string Text { get; init; } = string.Empty;
        public string ColourName { get; init; }
        public string Action { get; init; }
        public string LinkType { get; init; }
        public string LinkIdx { get; init; }
        public string ProvidedName { get; init; }

        /// <summary>
        /// The exact source text this segment came from. A renderer that draws only some kinds — the
        /// quest window draws links and colours but has no buttons — writes this back for the rest,
        /// so a kind it does not know survives verbatim instead of being dropped or rebuilt.
        /// </summary>
        public string RawText { get; init; } = string.Empty;

        /// <summary>
        /// True when markup was here, rather than a plain gap between two constructs. A renderer that
        /// draws a run on top of the line asks this to know whether the run still carries its source
        /// markers: <c>{text/White}</c> is markup even though white is the default colour, and its
        /// braces have to disappear.
        /// </summary>
        public bool IsMarkup => RawText != Text;
    }

    /// <summary>
    /// Turns one line of NPC dialogue into an ordered, complete list of segments: gaps are filled,
    /// overlapping markup is dropped, and big-button directives are separated out. No rendering
    /// and no client state — see docs/adr/0004-dialogue-grammar-in-one-parser.md.
    /// </summary>
    public static class DialogueLineParser
    {
        public const string TextColour = "White";
        public const string ActionColour = "Yellow";
        public const string UrlColour = "Yellow";
        public const string LinkColour = "Cyan";
        public const string ButtonColour = "RoyalBlue";

        private static readonly Regex BigButtonRegex = new Regex(@"<<((.*?)/(\@.*?))>>", RegexOptions.Compiled);
        private static readonly Regex ActionRegex = new Regex(@"<((.*?)/(\@.*?))>", RegexOptions.Compiled);
        private static readonly Regex ColourRegex = new Regex(@"{((.*?)/(.*?))}", RegexOptions.Compiled);
        private static readonly Regex UrlRegex = new Regex(@"\(((.*?)/(.*?))\)", RegexOptions.Compiled);

        private static readonly Regex MonsterLinkRegex = new Regex(@"\[MONSTER:(?<idx>\d+)(\|(?<name>[^\]]+))?\]|<\$MONSTER:(?<idx>\d+)>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex NpcLinkRegex = new Regex(@"\[NPC:(?<idx>\d+)(\|(?<name>[^\]]+))?\]|<\$NPC:(?<idx>\d+)>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ItemLinkRegex = new Regex(@"\[ITEM:(?<idx>\d+)(\|(?<name>[^\]]+))?\]|<\$ITEM:(?<idx>\d+)>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly struct Run
        {
            public Run(int start, int length, DialogueSegment segment)
            {
                Start = start;
                Length = length;
                Segment = segment;
            }

            public int Start { get; }
            public int Length { get; }
            public DialogueSegment Segment { get; }
            public int End => Start + Length;
        }

        /// <summary>Every segment of the line, big-button directives included.</summary>
        public static IReadOnlyList<DialogueSegment> Parse(string line)
        {
            if (string.IsNullOrEmpty(line)) return Array.Empty<DialogueSegment>();

            return BuildRuns(line).Select(run => run.Segment).ToList();
        }

        /// <summary>
        /// The line as it is drawn inline: big-button directives removed and neighbouring plain text
        /// merged back together, because the button text is not part of the visible sentence.
        /// </summary>
        public static IReadOnlyList<DialogueSegment> Inline(string line)
        {
            var merged = new List<DialogueSegment>();

            foreach (var segment in Parse(line))
            {
                if (segment.Kind == DialogueSegmentKind.BigButton) continue;

                if (segment.Kind == DialogueSegmentKind.Text && merged.Count > 0)
                {
                    var previous = merged[merged.Count - 1];
                    if (previous.Kind == DialogueSegmentKind.Text && previous.ColourName == segment.ColourName)
                    {
                        merged[merged.Count - 1] = new DialogueSegment
                        {
                            Kind = DialogueSegmentKind.Text,
                            Text = previous.Text + segment.Text,
                            ColourName = previous.ColourName,
                            RawText = previous.RawText + segment.RawText
                        };
                        continue;
                    }
                }

                merged.Add(segment);
            }

            return merged;
        }

        /// <summary>
        /// The line with every big-button directive cut out — and nothing else touched.
        /// </summary>
        /// <remarks>
        /// This must remove the directives' source spans, not rebuild the line from segment text:
        /// an entity link's segment carries no text (its label is resolved by the client), and an
        /// action segment carries only the words inside the brackets. Rebuilding dropped links and
        /// left nothing for the renderer to parse, which is exactly the regression this replaced.
        /// </remarks>
        public static string StripBigButtons(string line)
        {
            if (string.IsNullOrEmpty(line)) return line;
            if (!line.Contains("<<")) return line;

            return BigButtonRegex.Replace(line, string.Empty);
        }

        /// <summary>True when the line carries markup worth drawing segment by segment.</summary>
        public static bool HasInlineMarkup(IReadOnlyList<DialogueSegment> segments, string line)
        {
            if (segments == null || segments.Count == 0) return false;
            if (segments.Count > 1) return true;

            var only = segments[0];

            return only.Kind != DialogueSegmentKind.Text || only.Text != line;
        }

        private static List<Run> BuildRuns(string line)
        {
            var runs = new List<Run>();

            // Big buttons are parsed first and their spans are cut out of the line, exactly as the
            // client used to strip them before looking for inline markup.
            foreach (Match match in BigButtonRegex.Matches(line))
            {
                var (action, colour) = SplitActionAndColour(match.Groups[3].Value);

                runs.Add(new Run(match.Index, match.Length, new DialogueSegment
                {
                    Kind = DialogueSegmentKind.BigButton,
                    Text = match.Groups[2].Value,
                    Action = action,
                    ColourName = colour ?? ButtonColour,
                    RawText = match.Value
                }));
            }

            var buttonSpans = runs.Select(run => (run.Start, run.End)).ToList();

            foreach (Match match in ActionRegex.Matches(line))
            {
                if (OverlapsButton(match, buttonSpans)) continue;

                var (action, colour) = SplitActionAndColour(match.Groups[3].Value);

                runs.Add(new Run(match.Index, match.Length, new DialogueSegment
                {
                    Kind = DialogueSegmentKind.Action,
                    Text = match.Groups[2].Value,
                    Action = action,
                    ColourName = colour ?? ActionColour,
                    RawText = match.Value
                }));
            }

            foreach (Match match in ColourRegex.Matches(line))
            {
                if (OverlapsButton(match, buttonSpans)) continue;

                runs.Add(new Run(match.Index, match.Length, new DialogueSegment
                {
                    Kind = DialogueSegmentKind.Text,
                    Text = match.Groups[2].Value,
                    ColourName = string.IsNullOrWhiteSpace(match.Groups[3].Value) ? TextColour : match.Groups[3].Value,
                    RawText = match.Value
                }));
            }

            foreach (Match match in UrlRegex.Matches(line))
            {
                if (OverlapsButton(match, buttonSpans)) continue;

                runs.Add(new Run(match.Index, match.Length, new DialogueSegment
                {
                    Kind = DialogueSegmentKind.Url,
                    Text = match.Groups[2].Value,
                    Action = "URL:" + match.Groups[3].Value,
                    ColourName = UrlColour,
                    RawText = match.Value
                }));
            }

            AddEntityLinks(runs, line, MonsterLinkRegex, "MONSTER", buttonSpans);
            AddEntityLinks(runs, line, NpcLinkRegex, "NPC", buttonSpans);
            AddEntityLinks(runs, line, ItemLinkRegex, "ITEM", buttonSpans);

            return FillGaps(line, runs);
        }

        private static void AddEntityLinks(List<Run> runs, string line, Regex regex, string linkType, List<(int Start, int End)> buttonSpans)
        {
            foreach (Match match in regex.Matches(line))
            {
                if (OverlapsButton(match, buttonSpans)) continue;

                var idx = match.Groups["idx"];
                if (!idx.Success || string.IsNullOrEmpty(idx.Value)) continue;

                var name = match.Groups["name"];

                runs.Add(new Run(match.Index, match.Length, new DialogueSegment
                {
                    Kind = DialogueSegmentKind.EntityLink,
                    LinkType = linkType,
                    LinkIdx = idx.Value,
                    ProvidedName = name.Success ? name.Value : null,
                    ColourName = LinkColour,
                    RawText = match.Value
                }));
            }
        }

        private static bool OverlapsButton(Match match, List<(int Start, int End)> buttonSpans)
        {
            foreach (var span in buttonSpans)
            {
                if (match.Index < span.End && match.Index + match.Length > span.Start) return true;
            }

            return false;
        }

        private static (string Action, string Colour) SplitActionAndColour(string value)
        {
            var slash = value.IndexOf('/');

            if (slash < 0) return (value, null);

            return (value.Substring(0, slash), value.Substring(slash + 1));
        }

        private static List<Run> FillGaps(string line, List<Run> runs)
        {
            // Stable order: equal starts keep the order the grammars were tried in.
            var ordered = runs.OrderBy(run => run.Start).ToList();

            var filled = new List<Run>(ordered.Count * 2);
            var cursor = 0;

            foreach (var run in ordered)
            {
                if (run.Start < cursor) continue;

                if (run.Start > cursor)
                {
                    var gap = line.Substring(cursor, run.Start - cursor);

                    filled.Add(new Run(cursor, run.Start - cursor, new DialogueSegment
                    {
                        Kind = DialogueSegmentKind.Text,
                        Text = gap,
                        ColourName = TextColour,
                        RawText = gap
                    }));
                }

                filled.Add(run);
                cursor = run.Start + run.Length;
            }

            if (cursor < line.Length)
            {
                var tail = line.Substring(cursor);

                filled.Add(new Run(cursor, line.Length - cursor, new DialogueSegment
                {
                    Kind = DialogueSegmentKind.Text,
                    Text = tail,
                    ColourName = TextColour,
                    RawText = tail
                }));
            }

            return filled;
        }
    }
}
