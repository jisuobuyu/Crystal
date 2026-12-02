using System.Runtime.CompilerServices;
using Server;
using Server.MirDatabase;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// A spell leaving a book says whose book it left. One connection can own two books — the
    /// player's and the hero's — and the place index only means something inside one of them, so a
    /// removal that does not name the book deletes the wrong entry. See
    /// docs/adr/0017-the-spell-list-says-whose-book.md.
    /// </summary>
    [Collection("Envir")]
    public class SpellbookTests
    {
        /// <summary>Three spells, so a removal in the middle also proves the place is the place.</summary>
        private static List<UserMagic> Book() => new List<UserMagic>
        {
            new UserMagic(Spell.FireBall),
            new UserMagic(Spell.Healing),
            new UserMagic(Spell.ThunderBolt),
        };

        /// <summary>
        /// A hero has no connection of its own: its book is drawn in its owner's window, which is why
        /// the removal has to say whose book it means.
        /// </summary>
        private static HeroObject WithHero(TestPlayer owner, out HeroInfo heroInfo)
        {
            heroInfo = (HeroInfo)RuntimeHelpers.GetUninitializedObject(typeof(HeroInfo));
            heroInfo.Magics = Book();

            var hero = (HeroObject)RuntimeHelpers.GetUninitializedObject(typeof(HeroObject));
            hero.HInfo = heroInfo;
            hero.Info = heroInfo;
            hero.Owner = owner;

            return hero;
        }

        [Fact]
        public void APlayersSpellLeavingTheBookReachesThePlayerItself()
        {
            var player = Headless.Player(1, "Caster");
            player.Info.Magics = Book();

            player.RemoveMagicAt(1);

            var removal = Assert.Single(player.Packets.OfType<S.RemoveMagic>());
            Assert.Equal(1, removal.PlaceId);
            Assert.False(removal.Hero);

            Assert.Equal(new[] { Spell.FireBall, Spell.ThunderBolt }, player.Info.Magics.Select(magic => magic.Spell));
        }

        [Fact]
        public void AHerosSpellLeavingTheBookReachesItsOwnersWindow()
        {
            var player = Headless.Player(1, "Summoner");
            var hero = WithHero(player, out var heroInfo);

            hero.RemoveMagicAt(1);

            var removal = Assert.Single(player.Packets.OfType<S.RemoveMagic>());
            Assert.Equal(1, removal.PlaceId);
            Assert.True(removal.Hero, "the removal did not say the spell came from the hero's book");

            Assert.Equal(new[] { Spell.FireBall, Spell.ThunderBolt }, heroInfo.Magics.Select(magic => magic.Spell));
        }

        /// <summary>
        /// Emptying a book is a burst of removals from the end: the client removes by place, so
        /// ascending places would delete the wrong entries and then run off the list.
        /// </summary>
        [Fact]
        public void ClearingTheBookNamesThePlacesFromTheEnd()
        {
            var player = Headless.Player(1, "Caster");
            player.Info.Magics = Book();

            var count = player.ClearMagics();

            Assert.Equal(3, count);
            Assert.Empty(player.Info.Magics);
            Assert.Equal(new[] { 2, 1, 0 }, player.Packets.OfType<S.RemoveMagic>().Select(packet => packet.PlaceId));
            Assert.All(player.Packets.OfType<S.RemoveMagic>(), packet => Assert.False(packet.Hero));
        }
    }
}
