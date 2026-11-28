using Server.MirObjects;
using Xunit;

namespace Crystal.Tests
{
    public class EntityLinkScannerTests
    {
        private static List<string> Scan(string text)
        {
            var found = new List<string>();

            EntityLinkScanner.Scan(text, (type, index) => found.Add(type + ":" + index));

            return found;
        }

        [Fact]
        public void Scan_ReportsTypeAndIndex()
        {
            Assert.Equal(new[] { "ITEM:1" }, Scan("take <$ITEM:1> please"));
        }

        [Fact]
        public void Scan_NormalisesTypeToUpperCase()
        {
            Assert.Equal(new[] { "MONSTER:7" }, Scan("<$monster:7>"));
        }

        [Fact]
        public void Scan_ReportsEveryLinkInOrder()
        {
            Assert.Equal(new[] { "ITEM:2", "NPC:9", "MONSTER:4" }, Scan("a <$ITEM:2> b <$NPC:9> c <$MONSTER:4>"));
        }

        [Fact]
        public void Scan_IgnoresOtherInlineMarkup()
        {
            Assert.Empty(Scan("<<Next/@next>> <Buy/@buy> {Red/Text} {0} [ITEM:5]"));
        }

        [Fact]
        public void Scan_WithoutLinks_DoesNotInvokeCallback()
        {
            Assert.Empty(Scan("plain dialogue"));
            Assert.Empty(Scan("<$ITEM:notanindex>"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void Scan_EmptyInput_IsNoOp(string text)
        {
            Assert.Empty(Scan(text));
        }

        [Fact]
        public void Scan_Lines_VisitsEachLine()
        {
            var found = new List<string>();

            EntityLinkScanner.Scan(new[] { "one <$ITEM:1>", null, "two <$NPC:2>" }, (type, index) => found.Add(type + ":" + index));

            Assert.Equal(new[] { "ITEM:1", "NPC:2" }, found);
        }

        [Fact]
        public void Scan_NullLines_IsNoOp()
        {
            EntityLinkScanner.Scan((IEnumerable<string>)null, (type, index) => throw new InvalidOperationException("should not run"));
        }
    }
}
