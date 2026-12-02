using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// A bag has one client. A player's is its own connection; a hero has none of its own and is drawn
    /// in its owner's window, so the shared inventory code asks the body who draws it instead of
    /// handing a packet to <c>Enqueue</c> and hoping the hero forwards it — which it only did for a
    /// hand-picked few packet types. See docs/adr/0016-a-bag-has-one-client.md.
    /// </summary>
    [Collection("Envir")]
    public class HumanItemEchoTests
    {
        /// <summary>
        /// A hero built the way the hero panel's tests build one: owner, info and nothing else, because
        /// the constructor they skip would build a whole character.
        /// </summary>
        private static TestPlayer Summoner(out HeroObject hero)
        {
            var player = Headless.Player(1, "Summoner");

            hero = (HeroObject)RuntimeHelpers.GetUninitializedObject(typeof(HeroObject));
            hero.Owner = player;
            hero.Info = new CharacterInfo { Name = "Hero", Level = 10 };

            return player;
        }

        private static UserItem Item(ulong id)
        {
            var item = new UserItem(new ItemInfo
            {
                Index = 7001,
                Name = "HeroOre",
                Type = ItemType.Ore,
                StackSize = 1,
                Weight = 1,
            })
            {
                UniqueID = id,
            };

            return item;
        }

        [Fact]
        public void APlayerDrawsItsOwnBag()
        {
            var player = Headless.Player();

            Assert.Same(player, player.ClientPlayer);
        }

        [Fact]
        public void AHerosBagIsDrawnInItsOwnersWindow()
        {
            var player = Summoner(out var hero);

            Assert.Same(player, hero.ClientPlayer);
        }

        /// <summary>
        /// <c>GainItem</c> is the reachable way into the shared bag code; the helpers it uses are the
        /// same ones the expiry tick, the death drop and <c>ConsumeItem</c> use, none of which is
        /// public. The echo has to reach the owner, because a hero has no client of its own.
        /// </summary>
        [Fact]
        public void AnItemGainedByAHeroAppearsInItsOwnersWindow()
        {
            var player = Summoner(out var hero);

            hero.GainItem(Item(31));

            Assert.Equal(31ul, Assert.Single(player.Packets.OfType<S.GainedItem>()).Item.UniqueID);
            Assert.Single(hero.Info.Inventory, item => item != null && item.UniqueID == 31);
        }

        /// <summary>
        /// The durability figure goes to the player itself: the client looks the item up in the player's
        /// own grids, so the helper that emits it is skipped for a hero rather than routed to its owner.
        /// </summary>
        [Fact]
        public void AnItemsDurabilityFigureReachesThePlayer()
        {
            var player = Headless.Player();
            var item = Item(51);
            item.CurrentDura = 1_000;
            item.MaxDura = 5_000;

            player.DamageItem(item, 40, true);

            var packet = Assert.Single(player.Packets.OfType<S.DuraChanged>());
            Assert.Equal(51ul, packet.UniqueID);
            Assert.Equal((ushort)960, packet.CurrentDura);
        }

    }
}
