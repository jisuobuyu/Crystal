using Shared.Dialogue;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// The dialogue grammar used to live in seven static regexes spread over two dialogs. These are
    /// the rules themselves: what a line turns into, with no controls and no Graphics device.
    /// </summary>
    public class DialogueLineParserTests
    {
        [Fact]
        public void PlainText_IsOneTextSegment()
        {
            var segments = DialogueLineParser.Parse("Hello there");

            var only = Assert.Single(segments);
            Assert.Equal(DialogueSegmentKind.Text, only.Kind);
            Assert.Equal("Hello there", only.Text);
            Assert.Equal(DialogueLineParser.TextColour, only.ColourName);
        }

        [Fact]
        public void EnglishCjkAndPunctuation_SurviveVerbatim()
        {
            const string line = "你好，勇士！ Welcome to 比奇城。";

            var only = Assert.Single(DialogueLineParser.Parse(line));
            Assert.Equal(line, only.Text);
        }

        [Fact]
        public void ActionLink_CarriesItsAction()
        {
            var only = Assert.Single(DialogueLineParser.Parse("<Buy/@buy>"));

            Assert.Equal(DialogueSegmentKind.Action, only.Kind);
            Assert.Equal("Buy", only.Text);
            Assert.Equal("@buy", only.Action);
            Assert.Equal(DialogueLineParser.ActionColour, only.ColourName);
        }

        [Fact]
        public void ActionLink_WithColour_KeepsTheColour()
        {
            var only = Assert.Single(DialogueLineParser.Parse("<Buy/@buy/red>"));

            Assert.Equal("@buy", only.Action);
            Assert.Equal("red", only.ColourName);
        }

        [Fact]
        public void ColourRun_IsTextWithThatColour()
        {
            var only = Assert.Single(DialogueLineParser.Parse("{danger/red}"));

            Assert.Equal(DialogueSegmentKind.Text, only.Kind);
            Assert.Equal("danger", only.Text);
            Assert.Equal("red", only.ColourName);
        }

        [Fact]
        public void UrlLink_CarriesUrlAction()
        {
            var only = Assert.Single(DialogueLineParser.Parse("(site/http://example.com)"));

            Assert.Equal(DialogueSegmentKind.Url, only.Kind);
            Assert.Equal("site", only.Text);
            Assert.Equal("URL:http://example.com", only.Action);
            Assert.Equal(DialogueLineParser.UrlColour, only.ColourName);
        }

        [Fact]
        public void ItemLink_InBracketForm_CarriesIdxAndName()
        {
            var only = Assert.Single(DialogueLineParser.Parse("[ITEM:123|Sword]"));

            Assert.Equal(DialogueSegmentKind.EntityLink, only.Kind);
            Assert.Equal("ITEM", only.LinkType);
            Assert.Equal("123", only.LinkIdx);
            Assert.Equal("Sword", only.ProvidedName);
        }

        [Fact]
        public void ItemLink_InAngleForm_BecomesTheSameSegment()
        {
            // Both spellings reach the client verbatim: the server stopped rewriting <$ITEM:n> into
            // [ITEM:n|Name] once the client could resolve either (docs/adr/0004).
            var only = Assert.Single(DialogueLineParser.Parse("<$ITEM:123>"));

            Assert.Equal(DialogueSegmentKind.EntityLink, only.Kind);
            Assert.Equal("ITEM", only.LinkType);
            Assert.Equal("123", only.LinkIdx);
            Assert.Null(only.ProvidedName);
        }

        [Fact]
        public void MonsterAndNpcLinks_AreRecognised()
        {
            var monster = Assert.Single(DialogueLineParser.Parse("[MONSTER:7|Hen]"));
            var npc = Assert.Single(DialogueLineParser.Parse("[NPC:9]"));

            Assert.Equal("MONSTER", monster.LinkType);
            Assert.Equal("Hen", monster.ProvidedName);
            Assert.Equal("NPC", npc.LinkType);
            Assert.Equal("9", npc.LinkIdx);
        }

        [Fact]
        public void BigButton_IsItsOwnSegment()
        {
            var only = Assert.Single(DialogueLineParser.Parse("<<Accept/@accept>>"));

            Assert.Equal(DialogueSegmentKind.BigButton, only.Kind);
            Assert.Equal("Accept", only.Text);
            Assert.Equal("@accept", only.Action);
            Assert.Equal(DialogueLineParser.ButtonColour, only.ColourName);
        }

        [Fact]
        public void BigButton_SwallowsMarkupInsideIt()
        {
            // <Accept/@accept> also matches the action grammar; the outer directive wins.
            var segments = DialogueLineParser.Parse("<<Accept/@accept>>");

            Assert.DoesNotContain(segments, s => s.Kind == DialogueSegmentKind.Action);
        }

        [Fact]
        public void GapsBetweenMarkup_BecomeTextSegments()
        {
            var segments = DialogueLineParser.Parse("A {b/red} C");

            Assert.Equal(3, segments.Count);
            Assert.Equal("A ", segments[0].Text);
            Assert.Equal("b", segments[1].Text);
            Assert.Equal(" C", segments[2].Text);
        }

        [Fact]
        public void Inline_RemovesBigButtonsAndKeepsOneTextRun()
        {
            var inline = DialogueLineParser.Inline("Hi <<B/@b>> there");

            var only = Assert.Single(inline);
            Assert.Equal(DialogueSegmentKind.Text, only.Kind);
            Assert.Equal("Hi  there", only.Text);
        }

        [Fact]
        public void StripBigButtons_RemovesTheDirectiveOnly()
        {
            Assert.Equal("Hi  there", DialogueLineParser.StripBigButtons("Hi <<B/@b>> there"));
        }

        [Fact]
        public void StripBigButtons_LeavesInlineMarkupAlone()
        {
            Assert.Equal("<Buy/@buy>", DialogueLineParser.StripBigButtons("<Buy/@buy>"));
            Assert.Equal("<$ITEM:1>", DialogueLineParser.StripBigButtons("<$ITEM:1>"));
            Assert.Equal("[ITEM:1|Sword]", DialogueLineParser.StripBigButtons("[ITEM:1|Sword]"));
            Assert.Equal("{danger/red}", DialogueLineParser.StripBigButtons("{danger/red}"));
            Assert.Equal("(site/http://x)", DialogueLineParser.StripBigButtons("(site/http://x)"));
        }

        [Fact]
        public void StripBigButtons_RemovesOnlyTheDirectives()
        {
            Assert.Equal("Hi  there", DialogueLineParser.StripBigButtons("Hi <<B/@b>> there"));
            Assert.Equal(" text ", DialogueLineParser.StripBigButtons("<<A/@a>> text <<B/@b>>"));
        }

        [Fact]
        public void StrippingBigButtons_KeepsLinksClickable()
        {
            // Regression: the stripped line is what the renderer parses, so it must still contain
            // the link markup. Rebuilding it from segment text silently deleted every link.
            const string line = "Take <$ITEM:1> and [ITEM:2|Sword] now";

            var stripped = DialogueLineParser.StripBigButtons(line);

            Assert.Equal(line, stripped);
            Assert.Equal(2, DialogueLineParser.Inline(stripped).Count(s => s.Kind == DialogueSegmentKind.EntityLink));
        }

        [Fact]
        public void RawText_KeepsTheSourceOfEveryKind()
        {
            const string line = "A {b/red} <Buy/@buy> (site/http://x) [ITEM:1|Sword] <<Go/@go>>";

            var segments = DialogueLineParser.Parse(line);

            Assert.Contains(segments, s => s.Kind == DialogueSegmentKind.Text && s.RawText == "A ");
            Assert.Contains(segments, s => s.Kind == DialogueSegmentKind.Text && s.RawText == "{b/red}");
            Assert.Contains(segments, s => s.Kind == DialogueSegmentKind.Action && s.RawText == "<Buy/@buy>");
            Assert.Contains(segments, s => s.Kind == DialogueSegmentKind.Url && s.RawText == "(site/http://x)");
            Assert.Contains(segments, s => s.Kind == DialogueSegmentKind.EntityLink && s.RawText == "[ITEM:1|Sword]");
            Assert.Contains(segments, s => s.Kind == DialogueSegmentKind.BigButton && s.RawText == "<<Go/@go>>");
        }

        /// <summary>
        /// A quest line is prose as well as markup: "(10/20)" matches the url grammar, and the quest
        /// window has no url handler. `RawText` is what lets it put the parenthesis back untouched
        /// instead of dropping the brackets and colouring the progress figure.
        /// </summary>
        [Fact]
        public void ProseInParentheses_KeepsItsSourceSoACallerMayLeaveItAlone()
        {
            var only = Assert.Single(DialogueLineParser.Parse("(10/20)"));

            Assert.Equal(DialogueSegmentKind.Url, only.Kind);
            Assert.Equal("(10/20)", only.RawText);
        }

        [Fact]
        public void Inline_MergesRawTextWithTheTextRun()
        {
            var only = Assert.Single(DialogueLineParser.Inline("Hi <<B/@b>> there"));

            Assert.Equal("Hi  there", only.Text);
            Assert.Equal("Hi  there", only.RawText);
        }

        [Fact]
        public void HasInlineMarkup_IsFalseForPlainText()
        {
            var plain = "just words";
            Assert.False(DialogueLineParser.HasInlineMarkup(DialogueLineParser.Inline(plain), plain));

            var marked = "{danger/red}";
            Assert.True(DialogueLineParser.HasInlineMarkup(DialogueLineParser.Inline(marked), marked));
        }

        [Fact]
        public void HasInlineMarkup_IsFalseWhenOnlyAButtonRemains()
        {
            const string line = "<<Accept/@accept>>";
            var inline = DialogueLineParser.Inline(line);

            Assert.False(DialogueLineParser.HasInlineMarkup(inline, DialogueLineParser.StripBigButtons(line)));
        }

        /// <summary>
        /// "Was markup here" cannot be answered by comparing the colour with the default: white is the
        /// default and <c>{danger/White}</c> is still markup whose braces must disappear.
        /// </summary>
        [Fact]
        public void MarkupRunsAreToldApartFromPlainGapsByTheirSource()
        {
            var segments = DialogueLineParser.Parse("A {danger/White} C");

            Assert.Equal(3, segments.Count);
            Assert.False(segments[0].IsMarkup);
            Assert.True(segments[1].IsMarkup);
            Assert.False(segments[2].IsMarkup);

            Assert.False(Assert.Single(DialogueLineParser.Parse("just words")).IsMarkup);
        }
    }
}
