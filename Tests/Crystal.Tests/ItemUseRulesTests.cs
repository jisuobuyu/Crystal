using Server.MirObjects.Items;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// Whether an item may be used, beyond the gender/class/level requirements that are shared with
    /// wearing. These rules lived in the second half of a 326-line <c>CanUseItem</c>: recall scrolls
    /// in dungeons, resurrection scrolls on the living, guild skill scrolls for a non-leader, pet food
    /// with the wrong creature out.
    /// </summary>
    public class ItemUseRulesTests
    {
        private static ItemInfo Scroll(short shape) => new ItemInfo { Type = ItemType.Scroll, Shape = shape };

        private static ItemInfo Typed(ItemType type, short shape = 0) => new ItemInfo { Type = type, Shape = shape };

        private static ItemUseContext Context(
            bool escape = false,
            bool townTeleport = false,
            bool randomTeleport = false,
            bool potions = false,
            bool dead = false,
            bool riding = false,
            bool mount = false,
            bool rod = false,
            bool knowsSpell = false,
            bool inGuild = false,
            bool leader = false,
            bool guildSpellKnown = false,
            bool guildHasSpell = false,
            int creatures = 0,
            bool summoned = false,
            int? fullness = null)
        {
            return new ItemUseContext
            {
                MapBlocksEscape = escape,
                MapBlocksTownTeleport = townTeleport,
                MapBlocksRandomTeleport = randomTeleport,
                MapBlocksPotions = potions,
                Dead = dead,
                RidingMount = riding,
                HasMount = mount,
                HasFishingRod = rod,
                KnowsSpell = knowsSpell,
                InGuild = inGuild,
                IsGuildLeader = leader,
                GuildSpellDefinitionKnown = guildSpellKnown,
                GuildHasSpell = guildHasSpell,
                IntelligentCreatureCount = creatures,
                CreatureSummoned = summoned,
                SummonedCreatureFullness = fullness,
            };
        }

        [Fact]
        public void MissingDefinition_IsItemNotFound()
        {
            Assert.Equal(ItemActionReason.ItemNotFound, ItemUseRules.CheckUse(null, Context()));
        }

        [Fact]
        public void RecallScrollOnAMapWithoutEscape_IsRefused()
        {
            Assert.Equal(ItemActionReason.MapForbidsEscape, ItemUseRules.CheckUse(Scroll(0), Context(escape: true)));
            Assert.Equal(ItemActionReason.None, ItemUseRules.CheckUse(Scroll(0), Context()));
        }

        [Fact]
        public void TownScrollAndRandomScrollFollowTheirOwnMapFlags()
        {
            Assert.Equal(ItemActionReason.MapForbidsTownTeleport, ItemUseRules.CheckUse(Scroll(1), Context(townTeleport: true)));
            Assert.Equal(ItemActionReason.MapForbidsRandomTeleport, ItemUseRules.CheckUse(Scroll(2), Context(randomTeleport: true)));
            Assert.Equal(ItemActionReason.None, ItemUseRules.CheckUse(Scroll(1), Context(randomTeleport: true)));
        }

        [Fact]
        public void ResurrectionScrollOnTheLiving_IsRefused()
        {
            Assert.Equal(ItemActionReason.NotDead, ItemUseRules.CheckUse(Scroll(6), Context()));
            Assert.Equal(ItemActionReason.None, ItemUseRules.CheckUse(Scroll(6), Context(dead: true)));
        }

        [Fact]
        public void GuildSkillScrollWalksItsFourRulesInOrder()
        {
            var scroll = Scroll(10);

            Assert.Equal(ItemActionReason.GuildRequired, ItemUseRules.CheckUse(scroll, Context()));
            Assert.Equal(ItemActionReason.GuildLeaderRequired, ItemUseRules.CheckUse(scroll, Context(inGuild: true)));
            Assert.Equal(ItemActionReason.GuildSpellUnknown, ItemUseRules.CheckUse(scroll, Context(inGuild: true, leader: true)));
            Assert.Equal(ItemActionReason.GuildSpellAlreadyKnown,
                ItemUseRules.CheckUse(scroll, Context(inGuild: true, leader: true, guildSpellKnown: true, guildHasSpell: true)));
            Assert.Equal(ItemActionReason.None,
                ItemUseRules.CheckUse(scroll, Context(inGuild: true, leader: true, guildSpellKnown: true)));
        }

        [Fact]
        public void PotionOnAMapWithoutDrugs_IsRefused()
        {
            Assert.Equal(ItemActionReason.MapForbidsPotions, ItemUseRules.CheckUse(Typed(ItemType.Potion), Context(potions: true)));
        }

        [Fact]
        public void BookForASpellAlreadyKnown_IsRefused()
        {
            Assert.Equal(ItemActionReason.SpellAlreadyKnown, ItemUseRules.CheckUse(Typed(ItemType.Book), Context(knowsSpell: true)));
            Assert.Equal(ItemActionReason.None, ItemUseRules.CheckUse(Typed(ItemType.Book), Context()));
        }

        [Fact]
        public void MountGearWithoutAMount_IsRefused()
        {
            foreach (var type in new[] { ItemType.Saddle, ItemType.Ribbon, ItemType.Bells, ItemType.Mask, ItemType.Reins })
            {
                Assert.Equal(ItemActionReason.MountRequired, ItemUseRules.CheckUse(Typed(type), Context()));
                Assert.Equal(ItemActionReason.None, ItemUseRules.CheckUse(Typed(type), Context(mount: true)));
            }
        }

        [Fact]
        public void FishingGearWithoutARod_IsRefused()
        {
            Assert.Equal(ItemActionReason.FishingRodRequired, ItemUseRules.CheckUse(Typed(ItemType.Bait), Context()));
            Assert.Equal(ItemActionReason.None, ItemUseRules.CheckUse(Typed(ItemType.Bait), Context(rod: true)));
        }

        [Fact]
        public void CreatureFoodNeedsTheCreatureOutAndTheRightOne()
        {
            var food = Typed(ItemType.Pets, 23);

            Assert.Equal(ItemActionReason.CreatureRequired, ItemUseRules.CheckUse(food, Context()));
            Assert.Equal(ItemActionReason.MatchingCreatureRequired, ItemUseRules.CheckUse(food, Context(summoned: true)));
        }

        /// <summary>Food is for a hungry creature: 9900 is still hungry, 9901 is not.</summary>
        [Fact]
        public void CreatureFoodRefusesAFullCreature()
        {
            var food = Typed(ItemType.Pets, 23);

            Assert.Equal(ItemActionReason.CreatureNotHungry, ItemUseRules.CheckUse(food, Context(summoned: true, fullness: 9901)));
            Assert.Equal(ItemActionReason.None, ItemUseRules.CheckUse(food, Context(summoned: true, fullness: 9900)));
        }

        /// <summary>The vitalising pill is the opposite: only for a creature with no fullness left.</summary>
        [Fact]
        public void VitaliseRefusesACreatureThatIsNotEmpty()
        {
            var pill = Typed(ItemType.Pets, 24);

            Assert.Equal(ItemActionReason.CreatureNotEmpty, ItemUseRules.CheckUse(pill, Context(summoned: true, fullness: 1)));
            Assert.Equal(ItemActionReason.None, ItemUseRules.CheckUse(pill, Context(summoned: true, fullness: 0)));
        }

        [Fact]
        public void RenameStoneWithoutCreatures_IsRefused()
        {
            Assert.Equal(ItemActionReason.NothingToRename, ItemUseRules.CheckUse(Typed(ItemType.Pets, 20), Context()));
            Assert.Equal(ItemActionReason.None, ItemUseRules.CheckUse(Typed(ItemType.Pets, 20), Context(creatures: 1)));
        }

        [Fact]
        public void ArmourWhileRidingAMount_IsRefusedButScrollsAndPotionsAreNot()
        {
            Assert.Equal(ItemActionReason.RidingMountRestricted, ItemUseRules.CheckUse(Typed(ItemType.Armour), Context(riding: true)));
            Assert.Equal(ItemActionReason.None, ItemUseRules.CheckUse(Typed(ItemType.Potion), Context(riding: true)));
            Assert.Equal(ItemActionReason.None, ItemUseRules.CheckUse(Scroll(6), Context(riding: true, dead: true)));
        }

        /// <summary>
        /// The two creature bowls answered from inside the switch and never reached the mount check,
        /// so a mounted player can still feed a pet. That is behaviour, not an oversight.
        /// </summary>
        [Fact]
        public void CreatureBowlsSkipTheMountCheck()
        {
            Assert.Equal(ItemActionReason.None,
                ItemUseRules.CheckUse(Typed(ItemType.Pets, 23), Context(riding: true, summoned: true, fullness: 0)));
            Assert.Equal(ItemActionReason.None,
                ItemUseRules.CheckUse(Typed(ItemType.Pets, 24), Context(riding: true, summoned: true, fullness: 0)));
        }
    }
}
